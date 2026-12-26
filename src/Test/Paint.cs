using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Newtonsoft.Json.Linq;
using RampSolver;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Script_ = System.Func<System.Collections.IEnumerator>;

namespace Instachange
{
    // Trials for painting roads by itself: whether the game lets a mod do what the plan needs. Nothing of it is in a build that others get.
    public partial class TestSystem
    {
        private IEnumerable<KeyValuePair<string, Script_>> Paints() => new[]
        {
            C("all lines of the game", Sheet_), C("day, night, rain and snow", Weather), C("on a bridge", OnBridge), C("a lane moved", LaneMoved), C("our lines in place of the game's", InPlace), C("5,000 pieces", Many), C("the game's arrows hidden", ArrowsHidden), C("a word of short pieces", Word), C("switched off as it comes", SwitchedOff), C("the whole paint", Whole)
        };

        private PaintSystem Paint_ => World.GetOrCreateSystemManaged<PaintSystem>();

        // ---- the brush ----

        private sealed class Mark { public Entity prefab; public string name; public float width, length, side; /// <summary>Whether the game can give each piece a colour of its own.</summary>
            public bool tinted; }

        private List<Segment> m_Laid = new List<Segment>();
        private const double kLane = 3.6;

        /// <summary>One highway from south to north. Its right carriageway, 12 m to the east, is the one that is painted.</summary>
        private IEnumerator Highway(bool bridge = false)
        {
            Paint_.looks.Clear(); Paint_.On(true); yield return Until(() => World.GetOrCreateSystemManaged<RoadPaintSystem>().Roads == 0, 20); yield return Until(() => Paint_.Count() == 0, 20); Calm(); yield return Find(false); yield return Empty();
            yield return Put(New().Way(Lay.kHighway, m_Field, 0, -Out, Out).roads); bool stands = m_Layer.Built; if (bridge) { yield return Put(New().Way(Lay.kHighway, m_Field, 90, -Out, Out, 24, 0, Lay.kOver).roads); stands &= m_Layer.Built; }
            m_Laid = Roads().Where(r => !m_Start.Contains(r.id) && !r.owned).ToList(); if (!stands || m_Laid.Count == 0) throw new InvalidOperationException("the game refused the test's own roads");
        }

        private static V Right(V along) => new V(along.z, -along.x);
        /// <summary>A place on the right carriageway: metres north of the middle, and to the right of its line.</summary>
        private V At(double north, double right) => m_Field + new V(12 + right, north);
        /// <summary>The same on the bridge, which leads east: metres east, and to the right of the line of the carriageway that runs there.</summary>
        private V Up(double east, double right) => m_Field + new V(east, -12 - right);

        /// <summary>A straight piece on the road that is there, the upper one of two.</summary>
        private void Line(Entity prefab, V a, V b)
        {
            var mid = (a + b) * 0.5; var on = m_Laid.Select(s => { double far = s.curve.Distance(mid, out double t); return new { s.id, s.curve, far, high = s.curve.At(t).y }; }).Where(x => x.far < 9).OrderByDescending(x => Math.Round(x.high / 4)).ThenBy(x => x.far).FirstOrDefault() ?? throw new InvalidOperationException("no road to paint on"); on.curve.Distance(a, out double ta); on.curve.Distance(b, out double tb); var e = Definitions.To(on.id);
            var p = Definitions.To(new P(a, on.curve.At(ta).y)); var q = Definitions.To(new P(b, on.curve.At(tb).y)); Look_(e).strokes.Add(new PaintSystem.Stroke { prefab = prefab, curve = new Bezier4x3(p, math.lerp(p, q, 1 / 3f), math.lerp(p, q, 2 / 3f), q) });
        }

        private PaintSystem.Look Look_(Entity e) { if (!Paint_.looks.TryGetValue(e, out var look)) Paint_.looks[e] = look = new PaintSystem.Look(); return look; }

        private IEnumerator Renew(IEnumerable<Entity> roads) { World.GetOrCreateSystemManaged<TouchSystem>().roads.UnionWith(roads); yield return Frames(10); }
        private IEnumerator Renew() => Renew(Paint_.looks.Keys.ToList());

        /// <summary>The game paints again as it does without us.</summary>
        private IEnumerator Off() { foreach (var l in Paint_.looks.Values) { l.strokes.Clear(); l.hide = false; l.shift = 0; } yield return Renew(); Paint_.looks.Clear(); yield return Frames(3); }

        private void Pieces(string what) { int want = Paint_.looks.Values.Sum(l => Math.Min(l.strokes.Count, PaintSystem.kMost)), have = Paint_.Count(); m_To.Is(what, have == want, $"{have} of {want}"); }

        /// <summary>The lines that the game paints on a road, from its left side to its right.</summary>
        private List<Mark> Used(Segment s)
        {
            var road = EntityManager.GetComponentData<Curve>(Definitions.To(s.id)).m_Bezier; var r = new List<Mark>();
            foreach (var l in Paint_.Lines(Definitions.To(s.id), out _)) { var m = Mark_(EntityManager.GetComponentData<PrefabRef>(l).m_Prefab); if (m == null) continue; m.side = PaintSystem.Side(road, MathUtils.Position(EntityManager.GetComponentData<Curve>(l).m_Bezier, 0.5f)); r.Add(m); }
            return r.OrderBy(m => m.side).ToList();
        }

        private Mark Mark_(Entity prefab)
        {
            if (!EntityManager.HasComponent<NetLaneGeometryData>(prefab) || EntityManager.HasComponent<UtilityLaneData>(prefab)) return null; var size = EntityManager.GetComponentData<NetLaneGeometryData>(prefab).m_Size;
            return new Mark { prefab = prefab, name = World.GetOrCreateSystemManaged<PrefabSystem>().GetPrefabName(prefab), width = size.x, length = size.z, tinted = World.GetOrCreateSystemManaged<PrefabSystem>().TryGetPrefab<NetLaneGeometryPrefab>(prefab, out var p) && p.m_Meshes != null && p.m_Meshes.Any(m => m.m_Mesh != null && m.m_Mesh.Has<ColorProperties>()) };
        }

        private List<Mark> Marks()
        {
            using (var q = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<PrefabData>(), ComponentType.ReadOnly<SecondaryLaneData>(), ComponentType.ReadOnly<NetLaneGeometryData>(), ComponentType.ReadOnly<NetLaneArchetypeData>())) using (var all = q.ToEntityArray(Allocator.Temp)) return all.ToArray().Select(Mark_).Where(m => m != null).OrderBy(m => m.name, StringComparer.Ordinal).ToList();
        }

        private Segment Middle => m_Laid.OrderBy(s => s.curve.Distance(At(0, 0), out _)).First();
        /// <summary>The line at the edge of a highway goes on without a gap. The one between lanes is dashed.</summary>
        private Mark Solid { get { var used = Used(Middle); if (used.Count == 0) throw new InvalidOperationException("the game paints no lines on this highway"); return used.Last(); } }

        /// <summary>A yellow line of the game: a single one without gaps where there is one. White when it has none, and then the results say so.</summary>
        private Mark Yellow()
        {
            var all = Marks().Where(m => m.name.IndexOf("yellow", StringComparison.OrdinalIgnoreCase) >= 0).ToList(); Func<Mark, string, int> has = (m, word) => m.name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0;
            var best = all.OrderBy(m => has(m, "dash") + has(m, "double") + has(m, "cross") - has(m, "solid")).FirstOrDefault(); m_To.Add("the game has a yellow line", best != null ? Results.kPass : Results.kLook, best != null ? $"{best.name}, of {all.Count}" : "none with that name. See the pictures of all lines"); return best ?? Solid;
        }

        // ---- the weather ----

        private void Calm() => Sky(12, null, null);
        private void Sky(float hour, float? wet, float? warm)
        {
            var sun = World.GetOrCreateSystemManaged<PlanetarySystem>(); sun.overrideTime = true; sun.time = hour; var c = World.GetOrCreateSystemManaged<ClimateSystem>();
            void set(Game.OverridableProperty<float> p, float? to) { if (to.HasValue) p.overrideValue = to.Value; else p.overrideState = false; } set(c.precipitation, wet); set(c.cloudiness, wet); set(c.temperature, warm);
        }
        /// <summary>The game has its own time and weather again, and nothing is painted on what comes next.</summary>
        private void Natural()
        {
            RoadPaintSystem.Rest = false; if (m_WasOn.HasValue) { PaintChoice.Set(m_WasOn.Value, PaintChoice.Start); m_WasOn = null; } if (m_WasRegion != 0) { PaintChoice.Pick(m_WasRegion); m_WasRegion = 0; }
            if (!Paint_.Enabled) return; Paint_.On(false); World.GetOrCreateSystemManaged<PlanetarySystem>().overrideTime = false; var c = World.GetOrCreateSystemManaged<ClimateSystem>(); c.precipitation.overrideState = c.cloudiness.overrideState = c.temperature.overrideState = false;
        }
        private IEnumerator Lets(float seconds) { var time = World.GetOrCreateSystemManaged<SimulationSystem>(); time.selectedSpeed = 3; yield return Wait(seconds); time.selectedSpeed = 0; yield return Frames(5); }

        // ---- the trials ----

        /// <summary>Every painted line that the game has: a long piece, and a short one across. The results say which is which.</summary>
        private IEnumerator Sheet_()
        {
            yield return Highway(); var used = Used(Middle); m_To.Add("the game's lines on this highway, from left to right", used.Count > 0 ? Results.kPass : Results.kFail, string.Join("; ", used.Select(u => FormattableString.Invariant($"{u.name} at {u.side:0.0} m, {u.width:0.00} wide"))));
            var all = Marks(); const int page = 12; if (!m_To.Is("the game has painted lines to use", all.Count > 0, $"{all.Count}")) yield break;
            Func<int, double> north = i => -Out + 60 + i / 3 * 24;
            for (int i = 0; i < all.Count && north(i) < Out - 40; i++)
            {
                double x = (i % 3 - 1) * kLane, y = north(i); Line(all[i].prefab, At(y, x), At(y + 14, x)); Line(all[i].prefab, At(y + 16, x - 1.2), At(y + 18.4, x + 1.2));
                m_To.Add(all[i].name, Results.kPass, $"picture {i / page + 1}, row {i % page / 3 + 1} from below, {new[] { "left", "middle", "right" }[i % 3]}", new JObject { ["width"] = Math.Round(all[i].width, 3), ["length"] = Math.Round(all[i].length, 3), ["own_colours"] = all[i].tinted });
            }
            foreach (var s in m_Laid) Look_(Definitions.To(s.id)).hide = true; yield return Renew(); Pieces("all pieces are there");
            for (int p = 0; p * page < all.Count; p++) yield return Straight($"lines {p + 1}", At(north(p * page) + 45, 0), 95, 88);
            yield return Off(); Pieces("none is left when it is off"); yield return Empty();
        }

        /// <summary>A picture with north at the top, or with the compass direction that is given.</summary>
        private IEnumerator Straight(string what, V at, double zoom, double angle, double way = 0)
        {
            var shot = Shot(what, at, zoom, angle); bool more = shot.MoveNext(); World.GetOrCreateSystemManaged<Game.Rendering.CameraUpdateSystem>().gamePlayController.angle = new float2((float)way, (float)angle); if (!more) yield break; yield return shot.Current; yield return shot;
        }

        /// <summary>Stripes in a V, whose tips point to where the traffic comes from. every: metres between them. arms: degrees to the road.</summary>
        private void Stripes(Entity prefab, Func<double, double, V> place, double from, double to, double wide, double every, double arms)
        {
            double back = wide / 2 / Math.Tan(arms * Math.PI / 180); for (double s = from; s < to; s += every) foreach (int side in new[] { -1, 1 }) Line(prefab, place(s, 0), place(s + back, side * wide / 2));
        }

        /// <summary>White stripes between a yellow edge on the left and a white one on the right, as in the USA.</summary>
        private void Sample(Entity solid, Entity yellow, Func<double, double, V> place)
        {
            Stripes(solid, place, -45, -20, 6, 2.07, 45); Stripes(solid, place, -8, 17, 6, 4, 25); foreach (double x in new[] { -3.2, 3.2 }) for (double s = -50; s < 40; s += 30) Line(x < 0 ? yellow : solid, place(s, x), place(s + 30, x));
        }

        private IEnumerator Weather()
        {
            yield return Highway(); Sample(Solid.prefab, Yellow().prefab, At); yield return Renew(); Pieces("all pieces are there"); yield return Shot("day", At(0, 0), 90, 45); yield return Shot("day, low", At(0, 0), 60, 15); yield return Shot("day, far", At(0, 0), 400, 45); yield return Shot("day, very far", At(0, 0), 1100, 55);
            Sky(23, null, null); yield return Shot("night", At(0, 0), 90, 45, 3); Sky(12, 1, 15); yield return Lets(20); yield return Shot("rain", At(0, 0), 90, 45); Sky(12, 1, -15); yield return Lets(40); yield return Shot("snow", At(0, 0), 90, 45); Calm(); yield return Off(); yield return Empty();
        }

        private IEnumerator OnBridge()
        {
            yield return Highway(true); Entity solid = Solid.prefab, yellow = Yellow().prefab; Sample(solid, yellow, Up); Sample(solid, yellow, (s, x) => At(s - 90, x)); double least = Paint_.looks.Values.SelectMany(l => l.strokes).Max(s => s.curve.a.y) - Here.Ground(m_Field); m_To.Is("the bridge is up", least > 6, FormattableString.Invariant($"{least:0.0} m"));
            yield return Renew(); Pieces("all pieces are there"); yield return Shot("from above", Up(0, 0), 130, 60); yield return Shot("from the side", Up(0, 0), 110, 14); yield return Shot("from straight above", Up(0, 0), 110, 89); yield return Off(); yield return Empty();
        }

        /// <summary>Where the outer lane of a road is: its ends, how far to the right it goes in between, and its length.</summary>
        private double[] Outer(Entity road)
        {
            var line = EntityManager.GetComponentData<Curve>(road).m_Bezier; var parts = Paint_.Lanes(road, false).Select(l => { var c = EntityManager.GetComponentData<Curve>(l); return new { on = EntityManager.GetComponentData<EdgeLane>(l).m_EdgeDelta, c, side = PaintSystem.Side(line, MathUtils.Position(c.m_Bezier, 0.5f)) }; }).ToList(); if (parts.Count == 0) return new double[4];
            // The outer lane in each part of the road.
            var outer = parts.GroupBy(p => p.on).Select(g => g.OrderBy(p => p.side).Last()).ToList(); float side(float3 p) => PaintSystem.Side(line, p);
            var ends = outer.SelectMany(p => new[] { new { s = p.on.x, at = side(p.c.m_Bezier.a) }, new { s = p.on.y, at = side(p.c.m_Bezier.d) } }).ToList(); double most = outer.SelectMany(p => Enumerable.Range(0, 11).Select(i => side(MathUtils.Position(p.c.m_Bezier, i / 10f)))).Max();
            return new double[] { ends.OrderBy(e => e.s).First().at, ends.OrderBy(e => e.s).Last().at, most, outer.Sum(p => p.c.m_Length) };
        }

        private static string Tell(double[] o) => FormattableString.Invariant($"ends at {o[0]:0.00} and {o[1]:0.00}, at most {o[2]:0.00}, {o[3]:0.0} m long");
        private static bool Same(double[] a, double[] b, double most) => a.Zip(b, (x, y) => Math.Abs(x - y)).All(d => d < most);

        /// <summary>The outer lane one metre to the side: made anew by the game, saved, loaded, and back.</summary>
        private IEnumerator LaneMoved()
        {
            yield return Highway(); var road = Definitions.To(Middle.id); V at = Middle.curve.At(0.5).Flat; var solid = Solid.prefab; var was = Outer(road); if (!m_To.Is("the road has lanes", was[3] > 0, Tell(was))) yield break; yield return Shot("before", at, 90, 60);
            Look_(road).shift = 1; Line(solid, at + new V(kLane * 2, -10), at + new V(kLane * 2, 10)); yield return Renew(); var now = Outer(road); m_To.Is("the lane is moved by one metre", Math.Abs(now[2] - was[2] - 1) < 0.05, Tell(now)); m_To.Is("its ends stay", Math.Abs(now[0] - was[0]) + Math.Abs(now[1] - was[1]) < 0.02); yield return Shot("moved", at, 90, 60);
            yield return Renew(); yield return Renew(); m_To.Is("made anew by the game, it is the same", Same(now, Outer(road), 0.02), Tell(Outer(road)));
            int lines = Paint_.Lines(road, out _).Count; int neighbours = m_Laid.Count; var beside = EntityManager.GetComponentData<Edge>(road).m_Start; yield return Renew(new[] { beside }); m_To.Is("when only its junction is made anew, too", Same(now, Outer(road), 0.02), Tell(Outer(road))); Pieces("our line is still there");
            string name = $"{kCity} paint {DateTime.Now:yyyy-MM-dd HH-mm-ss}"; Paint_.LeftOut = -1; var saving = m_Clean.Keep(name); yield return Until(() => saving.IsCompleted, 240); if (!m_To.Is("the city is saved", saving.IsCompleted && saving.Result, name)) yield break; yield return Frames(30);
            m_To.Is("our pieces were left out of the save", Paint_.LeftOut == Paint_.Count() && Paint_.LeftOut > 0, $"{Paint_.LeftOut}"); m_To.Is("saving changes nothing in the city", Same(now, Outer(road), 0.02), Tell(Outer(road))); yield return Shot("after saving", at, 90, 60);
            var save = Save(name); if (!m_To.Is("the save is in the list", save != null)) yield break; Paint_.looks.Clear(); yield return Load(save); yield return Wait(3); World.GetOrCreateSystemManaged<SimulationSystem>().selectedSpeed = 0; yield return Frames(30);
            // The trial forgets everything when it loads, so this is what a player without the mod gets.
            m_Laid = Roads().Where(s => (s.curve.At(0.5).Flat - at).Length < 5).ToList(); if (!m_To.Is("the road is there after loading", m_Laid.Count > 0)) yield break; road = Definitions.To(m_Laid[0].id);
            m_To.Is("without us the loaded lane is where the game had it", Same(was, Outer(road), 0.05), Tell(Outer(road))); m_To.Is("without us none of our pieces is in the save", Paint_.Count() == 0, $"{Paint_.Count()}"); Paint_.Lines(road, out int drawn); m_To.Is("the game's lines are drawn", drawn > 0, $"{drawn}, {lines} before");
            bool knows = EntityManager.HasComponent<Moved>(road); m_To.Is("the road still knows that it was moved", knows && EntityManager.GetComponentData<Moved>(road).by == 1); yield return Shot("loaded without us", at, 90, 60);
            Look_(road).shift = 1; yield return Renew(); m_To.Is("it can be moved again", Same(now, Outer(road), 0.05), Tell(Outer(road))); yield return Off(); m_To.Is("off, it is where it was", Same(was, Outer(road), 0.05), Tell(Outer(road)));
            var near = m_Field; double r = m_Half; m_Start = new HashSet<Id>(Roads().Where(s => { var p = s.curve.At(0.5).Flat - near; return Math.Max(Math.Abs(p.x), Math.Abs(p.z)) > r; }).Select(s => s.id)); yield return Empty();
        }

        /// <summary>The game's lines hidden, ours in their place with the dashes of the USA, 3 m and 9 m between, and then the game's again.</summary>
        private IEnumerator InPlace()
        {
            yield return Highway(); var roads = m_Laid.Select(s => Definitions.To(s.id)).ToList(); Func<int> drawn = () => roads.Sum(e => { Paint_.Lines(e, out int n); return n; }); int was = drawn(); var used = Used(Middle); Entity solid = Solid.prefab, yellow = Yellow().prefab; m_To.Is("the game paints lines", was > 0, $"{was}"); yield return Shot("the game's", At(0, 0), 110, 45);
            foreach (var e in roads) Look_(e).hide = true; yield return Renew(); m_To.Is("they are hidden", drawn() == 0, $"{drawn()} are left"); yield return Shot("hidden", At(0, 0), 110, 45);
            // The same places as the game's lines, all but the outer two dashed.
            for (int i = 0; i < used.Count; i++) { bool edge = i == 0 || i == used.Count - 1; for (double s = -240; s < 240; s += edge ? 30 : 12) Line(i == 0 ? yellow : solid, At(s, used[i].side), At(s + (edge ? 30 : 3), used[i].side)); }
            yield return Renew(); Pieces("all pieces are there"); m_To.Is("the game's are still hidden", drawn() == 0, $"{drawn()}"); yield return Shot("ours", At(0, 0), 110, 45); yield return Shot("ours, far", At(0, 0), 400, 45);
            yield return Off(); m_To.Is("off, the game's are back", drawn() == was, $"{drawn()} of {was}"); m_To.Is("off, none of ours is left", Paint_.Count() == 0, $"{Paint_.Count()}"); yield return Shot("off", At(0, 0), 110, 45); yield return Empty();
        }

        private IEnumerator Many()
        {
            yield return Highway(); var solid = Solid.prefab; var rest = new List<string>(); double[] mean = new double[4];
            for (int round = 0; round < 2; round++)
            {
                if (round == 1)
                {
                    int n = 0; for (double s = -Out + 20; s < Out - 20 && n < 5000; s += 4) for (int k = 0; k < 8 && n < 5000; k++, n++) { double x = -5.2 + k * 1.4; Line(solid, At(s, x), At(s + 3, x)); if (n % 200 == 0) yield return null; }
                    yield return Frames(5); m_WorstFrame = 0; float from = Now; yield return Renew(); double made = m_WorstFrame; Pieces("all pieces are there"); m_To.Add("making them", made < 0.5 ? Results.kPass : Results.kLook, FormattableString.Invariant($"the longest frame {made * 1000:0} ms"));
                }
                for (int far = 0; far < 2; far++) { Turn(At(0, 0), far == 0 ? 250 : 1500, 45); yield return Wait(3); m_WorstFrame = m_FrameSum = 0; m_FrameCount = 0; yield return Wait(5); mean[round * 2 + far] = m_FrameSum / Math.Max(1, m_FrameCount); rest.Add($"{(round == 0 ? "without" : "with")}, {(far == 0 ? "near" : "far")}: {Speed()}"); }
            }
            double more = Math.Max(mean[2] - mean[0], mean[3] - mean[1]); m_To.Add("frames with 5,000 pieces", more < 0.002 ? Results.kPass : Results.kLook, FormattableString.Invariant($"{more * 1000:0.0} ms more for each frame. ") + string.Join("; ", rest));
            yield return Shot("near", At(0, 0), 150, 45); m_WorstFrame = 0; yield return Off(); m_To.Is("none is left when it is off", Paint_.Count() == 0, $"{Paint_.Count()}"); yield return Empty();
        }

        // ---- the game's arrows, and letters ----

        /// <summary>Two avenues that cross: the arrows of the game on their lanes hidden, made anew, saved, and shown again. Its lines are hidden too, for the picture: the zebra crossings have to stay.</summary>
        private IEnumerator ArrowsHidden()
        {
            const string avenue = "Large Road"; Paint_.looks.Clear(); Paint_.On(true); yield return Until(() => World.GetOrCreateSystemManaged<RoadPaintSystem>().Roads == 0, 20); yield return Until(() => Paint_.Count() == 0, 20); Calm(); yield return Find(false); yield return Empty(); yield return Put(New().Way(avenue, m_Field, 0, -300, 300, 0).Way(avenue, m_Field, 90, -300, 300, 0).roads); if (!m_Layer.Built) throw new InvalidOperationException("the game refused the test's own roads");
            m_Laid = Roads().Where(r => !m_Start.Contains(r.id) && !r.owned).ToList(); var arrows = World.GetOrCreateSystemManaged<GameArrowsSystem>(); var prefabs = World.GetOrCreateSystemManaged<PrefabSystem>(); var roads = m_Laid.Select(s => Definitions.To(s.id)).ToList(); var all = roads.Concat(roads.SelectMany(e => { var ends = EntityManager.GetComponentData<Edge>(e); return new[] { ends.m_Start, ends.m_End }; })).Distinct().ToList();
            Func<int> drawn = () => all.Sum(e => { arrows.On(e, out int n); return n; }); int was = drawn(); var kinds = all.SelectMany(e => arrows.On(e, out _)).Select(e => prefabs.GetPrefabName(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab)).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
            if (!m_To.Is("the game paints arrows", was > 0, $"{was}: {string.Join(", ", kinds)}")) { yield return Shot("no arrows", m_Field, 110, 60); yield return Off(); yield return Empty(); yield break; }
            // What else it paints there, by what it is for.
            foreach (var g in all.SelectMany(e => Paint_.Lines(e, out _)).Select(l => EntityManager.GetComponentData<PrefabRef>(l).m_Prefab).GroupBy(p => GameLines.Of(prefabs, p))) m_To.Add($"lines, {g.Key}", Results.kPass, $"{g.Count()}: {string.Join(", ", g.Select(p => prefabs.GetPrefabName(p)).Distinct())}");
            yield return Shot("the game's", m_Field, 110, 60); foreach (var e in all) arrows.Hide(e); yield return Frames(5); m_To.Is("they are hidden", drawn() == 0, $"{drawn()} are left"); yield return Shot("arrows hidden", m_Field, 110, 60);
            yield return Renew(roads); m_To.Is("made anew by the game, they are still hidden", drawn() == 0, $"{drawn()}"); Paint_.BeforeSave(); int saved = drawn(); Paint_.AfterSave(); m_To.Is("a saved city has them", saved == was, $"{saved} of {was}"); yield return Frames(3); m_To.Is("after saving they are still hidden", drawn() == 0, $"{drawn()}");
            foreach (var e in all) Look_(e).hide = true; yield return Renew(); yield return Shot("lines hidden too, zebra crossings stay", m_Field, 110, 60); arrows.ShowAll(); yield return Off(); yield return Frames(5); m_To.Is("off, they are back", drawn() == was, $"{drawn()} of {was}"); yield return Shot("off", m_Field, 110, 60); yield return Empty();
        }

        /// <summary>The word EXIT in letters of 2.5 m and in smaller ones, pieces from 0.1 to 3 m, and every width, white and yellow. The results say what the pictures of the game's lines show.</summary>
        private IEnumerator Word()
        {
            yield return Highway(); foreach (var s in m_Laid) Look_(Definitions.To(s.id)).hide = true; var types = World.GetOrCreateSystemManaged<LineTypesSystem>().types;
            foreach (var l in types.Known()) m_To.Add(l.name, l.seen ? Results.kPass : Results.kLook, FormattableString.Invariant($"{l.lines} side by side, {l.wide:0.00} m in {l.mesh:0.00}, {l.aside:0.00} aside, {(l.solid ? "no gaps" : "dashed")}, {(l.yellow ? "yellow" : "white")}, no piece under {l.shortest:0.00} m{(l.seen ? "" : ", a guess")}"));
            Func<double, bool, Rule, Entity> of = (wide, yellow, rule) => { var m = types.Find(wide, yellow, rule); m_To.Is(FormattableString.Invariant($"a line for {rule} {wide:0.00} m, {(yellow ? "yellow" : "white")}"), m.line != null && m.colour && Math.Abs(m.off) < 0.03, m.line == null ? "none" : FormattableString.Invariant($"{m.line.name}, {m.off:+0.00;-0.00;0.00} m off{(m.colour ? "" : ", white")}")); if (m.line == null) throw new InvalidOperationException("no line to paint with"); return m.line.prefab; };
            // Letters as lines in a square of 1: across, and up to where the traffic goes.
            var letters = new[] { new[] { 0, 0, 0, 1, 0, 1, 1, 1, 0, 0.5, 0.8, 0.5, 0, 0, 1, 0 }, new[] { 0.0, 0, 1, 1, 0, 1, 1, 0 }, new[] { 0.5, 0, 0.5, 1 }, new[] { 0.5, 0, 0.5, 1, 0, 1, 1, 1 } }; double y = -30; int n = 0;
            foreach (var size in new[] { new[] { 2.5, 0.5, 0.15 }, new[] { 1.6, 0.4, 0.1 }, new[] { 0.6, 0.3, 0.1 } })
            {
                var ink = of(size[2], false, Rule.Word); for (int i = 0; i < 4; i++) { double left = (i - 2) * size[1] * 1.5; var l = letters[i]; for (int k = 0; k < l.Length; k += 4, n++) Line(ink, At(y + l[k + 1] * size[0], left + l[k] * size[1]), At(y + l[k + 3] * size[0], left + l[k + 2] * size[1])); } y += size[0] + 2;
            }
            var thin = of(0.15, false, Rule.Word); for (int i = 0; i < 8; i++) Line(thin, At(-20, -2.8 + i * 0.8), At(-20 + new[] { 0.12, 0.2, 0.3, 0.5, 0.8, 1.2, 2, 3 }[i], -2.8 + i * 0.8));
            for (int i = 0; i < LineTypes.Widths.Length; i++) foreach (bool yellow in new[] { false, true }) Line(of(LineTypes.Widths[i], yellow, Rule.Stripe), At(yellow ? -8 : -14, -4.4 + i * 0.8), At(yellow ? -3 : -9, -4.4 + i * 0.8));
            yield return Renew(); Pieces("all pieces are there"); yield return Straight("a word, from above", At(-27, 0), 18, 88); yield return Straight("short pieces and widths, from above", At(-11, 0), 26, 88); yield return Straight("as a driver sees it", At(-24, 0), 30, 20); yield return Off(); yield return Empty();
        }

        // ---- everything together ----

        private int m_WasRegion;
        /// <summary>What the player had, while a test has the switch.</summary>
        private bool? m_WasOn;
        private void Switch(bool on) { m_WasOn = m_WasOn ?? PaintChoice.On; PaintChoice.Set(on, PaintChoice.Start); }

        /// <summary>From close by and in the direction of the traffic: where a ramp leaves the highway, the lane before that with its words, and where one joins. And a junction of the road.</summary>
        private IEnumerator Close(string name, Drawn plan)
        {
            var highway = plan.roads.Where(x => x.prefab.StartsWith("Highway Oneway", StringComparison.Ordinal)).ToList(); Func<Drawn.Road, bool, V> way = (x, end) => { V v = end ? x.curve[3].Flat - x.curve[2].Flat : x.curve[1].Flat - x.curve[0].Flat; return v * (1 / Math.Max(1e-6, v.Length)); }; Func<V, double> compass = v => Math.Atan2(v.x, v.z) * 180 / Math.PI;
            var exit = highway.FirstOrDefault(x => highway.Count(o => o.from == x.to) == 2 && highway.Count(o => o.to == x.to) == 1); var entry = highway.FirstOrDefault(x => highway.Count(o => o.to == x.from) == 2 && highway.Count(o => o.from == x.from) == 1);
            if (exit != null) { V at = exit.curve[3].Flat, v = way(exit, true); double c = compass(v); yield return Straight(name + ", exit", at + v * 15, 60, 70, c); yield return Straight(name + ", exit, low", at, 45, 18, c); yield return Straight(name + ", before the exit", at - v * 70, 90, 60, c); }
            if (entry != null) { V at = entry.curve[0].Flat, v = way(entry, false); yield return Straight(name + ", entry", at + v * 10, 70, 60, compass(v)); }
            var ramp = highway.FirstOrDefault(x => plan.roads.Any(o => !highway.Contains(o) && (o.from == x.to || o.to == x.to))); if (ramp != null) yield return Straight(name + ", road", ramp.curve[3].Flat, 80, 65, compass(way(ramp, true)));
        }

        /// <summary>The lanes around the test's field as the mod read them, in a file beside the pictures. PaintTest can work out and draw the same paint from it.</summary>
        private void Keep(RoadPainter painter)
        {
            Func<P, JArray> place = p => new JArray(Math.Round(p.x - m_Field.x, 3), Math.Round(p.y, 3), Math.Round(p.z - m_Field.z, 3)); var all = new JArray(); foreach (var r in painter.Known_.Where(r => Math.Abs((r.box.x0 + r.box.x1) / 2 - m_Field.x) < Out && Math.Abs((r.box.z0 + r.box.z1) / 2 - m_Field.z) < Out))
                all.Add(new JObject { ["road"] = r.road, ["role"] = r.role.ToString(), ["lanes"] = new JArray(r.lanes.Select(l => new JObject { ["curve"] = new JArray(l.curve.Select(place)), ["width"] = Math.Round(l.width, 3), ["speed"] = Math.Round(l.speed, 1), ["from"] = l.from.ToString(), ["to"] = l.to.ToString(), ["kind"] = string.Join(" ", new[] { l.node ? "node" : null, l.highway ? "highway" : null, l.stops ? "stops" : null, l.yields ? "yields" : null, l.rare ? "rare" : null }.Where(x => x != null)) })) });
            System.IO.File.WriteAllText(System.IO.Path.Combine(m_To.folder, "lanes-read.json"), all.ToString(Newtonsoft.Json.Formatting.None)); m_To.Add("the lanes around were written down", Results.kPass, $"{all.Count} roads, lanes-read.json");
        }

        /// <summary>What players get who never touched the switch: the game's own roads, with nothing of ours on them.</summary>
        private IEnumerator SwitchedOff()
        {
            m_To.Add("the switch is off by itself", PaintChoice.On ? Results.kLook : Results.kPass, PaintChoice.On ? "it was switched on by hand on the page in the options" : null); Switch(false); Calm(); yield return Find(false); yield return Empty(); var layer = World.GetOrCreateSystemManaged<RoadPaintSystem>(); var arrows = World.GetOrCreateSystemManaged<GameArrowsSystem>();
            yield return Pick("Partial cloverleaf A"); yield return Aim(m_Field); if (m_Tool.Plan == null || !m_Tool.Buildable) { Answer("the game takes it", Told()); Natural(); yield break; } var plan = m_Tool.Plan; yield return Build(true, false); yield return Frames(120);
            m_To.Is("no road is painted and no lane is moved", layer.Roads == 0 && layer.Pieces == 0 && layer.MovedLanes == 0 && Paint_.Count() == 0, $"{layer.Roads} roads, {layer.Pieces} and {Paint_.Count()} pieces, {layer.MovedLanes} lanes");
            var roads = Roads().Where(r => !r.owned).Select(r => Definitions.To(r.id)).ToList(); int all = 0, drawn = 0; foreach (var road in roads) { all += arrows.On(road, out int n).Count; drawn += n; } m_To.Is("the game's arrows are all drawn", all == drawn, $"{drawn} of {all}");
            yield return Shot("never switched on", plan, 60); yield return Close("never switched on", plan); Natural(); yield return Empty();
        }

        /// <summary>With the switch on: an interchange is built, and painted by itself in the look of each region. Then as it is saved, and given back to the game.</summary>
        private IEnumerator Whole()
        {
            Calm(); yield return Find(false); yield return Empty(); var layer = World.GetOrCreateSystemManaged<RoadPaintSystem>(); var painter = World.GetOrCreateSystemManaged<RoadPainter>(); Switch(true); yield return Frames(5);
            yield return Until(() => painter.Idle, 30); int before = layer.Pieces; yield return Pick("Partial cloverleaf A"); yield return Aim(m_Field); if (m_Tool.Plan == null || !m_Tool.Buildable) { Answer("the game takes it", Told()); yield break; } var plan = m_Tool.Plan; yield return Build(true, false); float from = Now; yield return Frames(30); yield return Until(() => painter.Idle, 60);
            m_To.Is("it is painted by itself", !layer.Failed && layer.Pieces > before, FormattableString.Invariant($"{layer.Pieces - before} pieces on {layer.Roads} roads after {Now - from:0.0} s")); if (layer.Failed) { m_To.Is("the log says why", false, "look for Road paint in Instachange.log"); yield return Shot("the game's lines", plan); yield return Empty(); yield break; }
            Keep(painter); m_WasRegion = PaintPick.Number(PaintChoice.Region); foreach (var g in Region.All) { PaintChoice.Pick(PaintPick.Number(g)); yield return Frames(10); yield return Until(() => painter.Idle, 60); yield return Frames(60); m_To.Is(g.name + " is painted", !layer.Failed && layer.Pieces > 0, $"{layer.Pieces} pieces in the city"); yield return Shot(g.name, plan, 60); yield return Close(g.name, plan); }
            int all = Paint_.Count(), moved = layer.MovedLanes; layer.BeforeSave(); int left = layer.LeftOut; layer.AfterSave(); yield return Frames(20); m_To.Is("saving leaves all pieces out and brings them back", left == all && all > 0 && Paint_.Count() == all && !layer.Failed, $"{left} of {all}, then {Paint_.Count()}"); m_To.Is("and the moved lanes too", layer.MovedLanes == moved, $"{layer.MovedLanes} of {moved}");
            Switch(false); yield return Frames(120); m_To.Is("off, no road is painted and no lane is moved", Paint_.Count() == 0 && layer.MovedLanes == 0, $"{Paint_.Count()} pieces, {layer.MovedLanes} lanes"); yield return Shot("off", plan, 60); yield return Close("off", plan); Natural(); yield return Empty();
        }
    }
}
