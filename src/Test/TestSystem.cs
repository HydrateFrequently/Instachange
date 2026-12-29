using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Colossal.IO.AssetDatabase;
using Colossal.UI.Binding;
using Game;
using Game.Assets;
using Game.City;
using Game.Prefabs;
using Game.Rendering;
using Game.SceneFlow;
using Game.Simulation;
using Game.Tools;
using Game.UI;
using Game.UI.Menu;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RampSolver;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Path = System.IO.Path;

namespace Instachange
{
    /// <summary>
    /// Tests the mod in the game without a person: only in a build with GameTest, and only when the file selftest.json lies beside the DLL when the game starts. That file
    /// is taken away at once, so the next start is a normal one. It opens a new city on a map of the game, moves a pointer of its own through the player's tool, compares what
    /// comes of it, and writes results and pictures to a folder. The player's cities are not loaded, and never written to. See docs/testing.md. The cases are in Cases.cs.
    /// </summary>
    public partial class TestSystem : GameSystemBase
    {
        private const string kMap = "Plains", kCity = "Instachange test";
        /// <summary>Seconds until a case counts as hanging, and until the menu has settled.</summary>
        private const float kMostCase = 420, kMenu = 6;

        private Order m_Order;
        private Results m_To;
        private string m_Beside;
        private bool m_Looked, m_Loading;
        private int m_City = -1;
        private float m_Since, m_CaseSince;
        private readonly Stack<IEnumerator> m_Run = new Stack<IEnumerator>();
        /// <summary>How deep the scripts were nested when the case began. What goes wrong inside ends only the case.</summary>
        private int m_CaseDepth = -1;
        private float m_WorstFrame, m_FrameSum; private int m_FrameCount;

        private InterchangeTool m_Tool;
        private ToolSystem m_Tools;
        private RulesSystem m_Rules;
        private CleanSystem m_Clean;
        private LayTool m_Layer;
        private Hand m_Hand;

        protected override void OnCreate()
        {
            base.OnCreate(); s_Here = this; m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>(); m_Rules = World.GetOrCreateSystemManaged<RulesSystem>();
            m_Clean = World.GetOrCreateSystemManaged<CleanSystem>(); m_Layer = World.GetOrCreateSystemManaged<LayTool>();
        }

        protected override void OnUpdate()
        {
            float dt = UnityEngine.Time.unscaledDeltaTime; m_WorstFrame = Math.Max(m_WorstFrame, dt); m_FrameSum += dt; m_FrameCount++;
            Note(); if (m_Order == null) { if (s_Pressed) { s_Pressed = false; Ask(); } else if (!m_Looked) Look(); return; }
            if (m_Run.Count == 0) return; Banner();
            try
            {
                if (UnityEngine.InputSystem.Keyboard.current?.endKey.isPressed == true) { Stop("Stopped with the End key"); return; }
                if (m_City >= 0 && !m_Loading && (m_City != MainThreadSystem.Number || !MainThreadSystem.InCity)) { Stop("The city was closed"); return; }
                if (m_Skip && m_CaseDepth >= 0 && !m_Loading) { m_To.Add("runs to its end", Results.kLook, $"left out with the button after {Now - m_CaseSince:0} s"); m_Skipped = true; Leave(); }
                if (Weigh() is string full) { Stop(full); return; }
                if (m_CaseDepth >= 0 && Now - m_CaseSince > kMostCase) throw new TimeoutException($"it took longer than {kMostCase} seconds");
                // Scripts run until one waits for the next frame. The last one ends the test itself, and then none is left.
                while (m_Run.Count > 0) { var top = m_Run.Peek(); bool more = top.MoveNext(); if (m_Run.Count == 0) return; if (!more) { m_Run.Pop(); continue; } if (top.Current is IEnumerator inner) { m_Run.Push(inner); continue; } return; }
            }
            catch (Exception e)
            {
                Mod.log.Warn("test: " + e);
                if (m_CaseDepth < 0) { Stop("It broke off: " + e.Message); return; }
                m_To.Add("runs to its end", Results.kFail, e.GetType().Name + ": " + e.Message); Leave();
            }
        }

        /// <summary>Ends the case that runs. The next one clears the land itself.</summary>
        private void Leave() { m_Skip = false; while (m_Run.Count > m_CaseDepth) m_Run.Pop(); m_CaseDepth = -1; m_Layer.Drop(); Hide(false); LetGo(); }

        private static float Now => UnityEngine.Time.realtimeSinceStartup;

        /// <summary>Whether there is an order. Asked once, in the main menu.</summary>
        private void Look()
        {
            var gm = GameManager.instance; if (gm == null || gm.isGameLoading || gm.gameMode != GameMode.MainMenu) { m_Since = Now; return; } if (Now - m_Since < kMenu) return; m_Looked = true;
            try
            {
                m_Beside = Beside(); string file = m_Beside == null ? null : Path.Combine(m_Beside, Order.kFile); if (file == null || !File.Exists(file)) { Mod.log.Info("Test build, no test asked for"); return; }
                string text = File.ReadAllText(file); File.Delete(file); m_Order = Order.Read(text); Running = true; Mod.log.Info("Test: " + m_Order.name);
            }
            catch (Exception e) { Mod.log.Error(e, "test, reading its order"); m_Order = null; return; }
            m_Run.Push(All());
        }

        private Results Open()
        {
            string name = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Results.File_(m_Order.name);
            if (!string.IsNullOrEmpty(m_Order.results)) try { return new Results(Path.Combine(m_Order.results, name)); } catch (Exception e) { Mod.log.Warn("Test: its own folder is used, because the other can't be written: " + e.GetType().Name); }
            return new Results(Path.Combine(Colossal.PSI.Environment.EnvPath.kUserDataPath, "ModsData", "Instachange", "tests", name));
        }

        private IEnumerator All()
        {
            Application.runInBackground = true; m_To = Open(); Setup("Mod", typeof(Mod).Assembly.GetName().Version.ToString(3) + ", built " + typeof(Mod).Assembly.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 8)); Setup("Game", Game.Version.current.shortVersion);
            m_To.Write("It is still running."); if (m_Order.mine) yield return Mine(); else yield return Load(null); m_City = MainThreadSystem.Number;
            yield return Wait(3); World.GetOrCreateSystemManaged<SimulationSystem>().selectedSpeed = 0; yield return Frames(5);
            Setup("Traffic", OtherMod.Traffic.On ? "on" : "not there"); Setup("Traffic Manager", OtherMod.Manager.On ? "on" : "not there"); Setup("Median Controller", OtherMod.Medians.On ? "on" : "not there"); Setup("Screen", $"{Screen.width} x {Screen.height}");
            m_Start = new HashSet<Id>(Roads().Select(s => s.id));
            if (m_Order.news != null) Setup("New since " + m_Order.news.since, m_Order.news.Words); var groups = m_Order.run.Select(name => new { name, cases = Cases(m_Order, name) }).ToList(); m_Progress = new Progress(groups.Where(g => g.cases != null).SelectMany(g => g.cases.Select(c => g.name)));
            foreach (var part in groups)
            {
                string group = part.name; var g = part.cases; m_To.group = group; m_To.name = ""; if (g == null) { m_To.Add("is known", Results.kFail, "there is no such group"); continue; }
                foreach (var c in g) { m_Progress.Begin(c.Key); float from = Now; yield return Case(c.Key, c.Value()); EndWeighing(); if (m_Skipped) m_Progress.Skip(); else m_Progress.End(Now - from); m_Skip = m_Skipped = false; m_To.Write("It is still running."); }
                yield return Left(false);
            }
            yield return Left(true); Stop("It ran to its end");
        }

        /// <summary>The cases of a group that this order wants, or null when there is no such group.</summary>
        private List<KeyValuePair<string, Func<IEnumerator>>> Cases(Order order, string group) => Group(group, order.news)?.Where(c => order.Wants(group, c.Key)).ToList();
        private string Takes(Order order) => Progress.Words(Progress.Whole(order.run.SelectMany(g => (Cases(order, g) ?? new List<KeyValuePair<string, Func<IEnumerator>>>()).Select(c => g))));

        private IEnumerator Case(string name, IEnumerator body)
        {
            m_To.name = name; Mod.log.Info($"Test: {m_To.group} / {name}"); m_CaseSince = Now; m_CaseDepth = m_Run.Count; BeginWeighing(); yield return body; m_CaseDepth = -1; LetGo();
        }

        private void LetGo() { Clock = false; HideMods(false); Natural(); Lines(false); Tight(false); if (m_Tool.hand != null) m_Tool.hand = null; }
        private void Setup(string what, string value) { m_To.setup[what] = value; }

        private void Stop(string why)
        {
            m_Run.Clear(); m_CaseDepth = -1; LetGo(); m_Layer.Drop(); NoBanner(); m_To?.Write(why + "."); Mod.log.Info($"Test: {why}. {m_To?.Line}");
            try { string log = Path.Combine(Colossal.PSI.Environment.EnvPath.kUserDataPath, "Logs", "Instachange.log"); if (m_To != null && File.Exists(log)) using (var from = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var to = File.Create(Path.Combine(m_To.folder, "Instachange.log"))) from.CopyTo(to); } catch (IOException e) { Mod.log.Warn("Test, copying the log: " + e.Message); }
            var order = m_Order; bool open = m_City >= 0 && !m_Loading && m_City == MainThreadSystem.Number && MainThreadSystem.InCity; m_City = -1; World.GetOrCreateSystemManaged<AutoSaveSystem>().Enabled = true; bool ended = why.StartsWith("It ran", StringComparison.Ordinal);
            if (order.button) { m_Order = null; Say(why + (ended && order.news == null && !order.without ? ".\n\nThe short part without the traffic mods is still to come. Switch off Traffic and Traffic Manager in your playset, start the game again and press the same button" : ""), open); return; }
            if (ended && order.quit) GameManager.QuitGame();
        }

        // ---- waiting ----

        private static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        private static IEnumerator Wait(float seconds) { float end = Now + seconds; while (Now < end) yield return null; }
        /// <summary>Waits until something is so. After the seconds the script goes on all the same.</summary>
        private static IEnumerator Until(Func<bool> so, float seconds) { float end = Now + seconds; while (!so() && Now < end) yield return null; }

        // ---- the city ----

        /// <summary>
        /// A new city as the game's own New Game makes it, with everything unlocked and money without end, or a save. As Subcontractor's test did it (reference/src/Bench.cs), which ran in the game.
        /// </summary>
        private IEnumerator Load(SaveGameMetadata save)
        {
            m_Loading = true; MapInfo map = null; if (save == null) foreach (var m in AssetDatabase.global.GetAssets<MapMetadata>()) if (m.target != null && m.target.displayName == kMap) { map = m.target; map.metaData = m; break; }
            if (save == null && map == null) throw new InvalidOperationException($"the game's map {kMap} was not found");
            // The key for a quick save takes the name of the last save. In the test city it would replace a save of the player.
            var last = typeof(MenuUISystem).GetField("m_LastSaveNameBinding", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(World.GetOrCreateSystemManaged<MenuUISystem>()) as ValueBinding<string>; if (last == null) throw new InvalidOperationException("the game keeps the name for quick saves elsewhere");
            last.Update(null); World.GetOrCreateSystemManaged<AutoSaveSystem>().Enabled = false; Colossal.PSI.Common.PlatformManager.instance.achievementsEnabled = false; var done = new TaskCompletionSource<bool>();
            _ = Colossal.TaskManager.instance.EnqueueTask("SaveLoadGame", async () =>
            {
                try
                {
                    var meta = World.GetOrCreateSystemManaged<MapMetadataSystem>(); meta.mapName = save?.target.mapName ?? map.displayName; meta.prefabReferences = save?.target.prefabReferences ?? map.prefabReferences;
                    if (save == null)
                    {
                        var c = World.GetOrCreateSystemManaged<CityConfigurationSystem>(); c.overrideLoadedOptions = true; c.overrideThemeName = map.theme; c.overrideCityName = kCity; c.overrideLeftHandTraffic = false; c.overrideNaturalDisasters = false;
                        c.overrideUnlockAll = true; c.overrideUnlimitedMoney = true; c.overrideUnlockMapTiles = true; World.GetOrCreateSystemManaged<TimeSystem>().startingYear = 2026;
                    }
                    World.GetOrCreateSystemManaged<Game.Prefabs.Modes.GameModeSystem>().overrideMode = save?.target.gameMode;
                    done.TrySetResult(await (save == null ? GameManager.instance.Load(GameMode.Game, Colossal.Serialization.Entities.Purpose.NewGame, map.metaData) : GameManager.instance.Load(GameMode.Game, Colossal.Serialization.Entities.Purpose.LoadGame, save)));
                    last.Update(null);
                }
                catch (Exception e) { done.TrySetException(e); }
            }, 1);
            while (!done.Task.IsCompleted) yield return null; if (!done.Task.GetAwaiter().GetResult()) throw new InvalidOperationException("the game could not load the city");
            yield return Until(() => MainThreadSystem.InCity, 180); if (!MainThreadSystem.InCity) throw new TimeoutException("the city did not open"); m_City = MainThreadSystem.Number; m_Loading = false; m_CaseSince = Now;
        }

        /// <summary>Waits for the player to load a city. It is not written to: no autosave, no quick save under its name, and the clean-up saves under a new one.</summary>
        private IEnumerator Mine()
        {
            Mod.log.Info("Test: waiting for a city"); while (!MainThreadSystem.InCity) yield return null; World.GetOrCreateSystemManaged<AutoSaveSystem>().Enabled = false;
            (typeof(MenuUISystem).GetField("m_LastSaveNameBinding", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(World.GetOrCreateSystemManaged<MenuUISystem>()) as ValueBinding<string>)?.Update(null);
        }

        private City Here => new City(MainThreadSystem.Instance);
        /// <summary>What was in the city from the start, such as the highways to other cities.</summary>
        private HashSet<Id> m_Start = new HashSet<Id>();
        private List<Segment> Roads() => Here.Near(new V(-8000, -8000), new V(8000, 8000));

        /// <summary>Takes everything away that the test has built, and puts the land back. land: false leaves its cuttings and banks for what comes next.</summary>
        private IEnumerator Empty(bool land = true) { yield return Clear(); if (land) yield return Restore(); }

        private IEnumerator Clear()
        {
            for (int i = 0; i < 3; i++)
            {
                var old = Roads().Where(s => !m_Start.Contains(s.id) && !s.owned).ToList(); if (old.Count == 0) yield break;
                var d = new Drawn(); d.remove.AddRange(old.Select(s => s.id)); yield return Put(d);
            }
            int left = Roads().Count(s => !m_Start.Contains(s.id) && !s.owned); if (left > 0) Mod.log.Warn($"Test: {left} roads are left");
        }

        /// <summary>Builds roads. The game's tool of before is not there any more afterwards.</summary>
        private IEnumerator Put(Drawn what) { m_Layer.Lay(what); yield return Until(() => !m_Layer.Busy, 20); yield return Frames(12); }

        private V m_Field, m_Hill; private double m_Half; private bool m_HasField, m_HasHill;

        /// <summary>An empty and dry place, the flattest of the map and then made flat, and one on a hill, well away from it. The same on every run, because the map is.</summary>
        private IEnumerator Find(bool hill)
        {
            const double kHill = 700; if (hill ? m_HasHill : m_HasField) yield break; if (m_HasField || m_HasHill) yield return Empty();
            Func<V, double, bool> apart = (c, half) => { if (hill ? !m_HasField : !m_HasHill) return true; var d = c - (hill ? m_Field : m_Hill); return Math.Max(Math.Abs(d.x), Math.Abs(d.z)) > half + (hill ? m_Half : kHill) + 2 * kRim; };
            foreach (double half in hill ? new[] { 1300.0, 1000, kHill } : new[] { 1500.0, 1200, 900 })
            {
                double least = 1e9; V best = default; var city = Here; int n = 0;
                foreach (var c in Enumerable.Range(0, 1369).Select(i => new V((i % 37 - 18) * 300, (i / 37 - 18) * 300)).Where(c => Math.Max(Math.Abs(c.x), Math.Abs(c.z)) + half < 6900 && apart(c, hill ? kHill : half)).OrderBy(c => c.Length).ThenBy(c => c.x).ThenBy(c => c.z))
                {
                    if (++n % 4 == 0) { yield return null; city = Here; } double range = Range(city, c, hill ? kHill : half); if (range > 1e8 || hill && !Free(city, c, half)) continue; double bad = hill ? Math.Abs(range - 60) : range; if (bad < least) { least = bad; best = c; } if (bad < (hill ? 8 : 5)) break;
                }
                // A hill of about the right height with less room is better than a flat place or a mountain with more.
                if (least > (hill && half > kHill ? 25 : 1e8)) continue; if (hill) { m_Hill = best; m_HasHill = true; } else { m_Field = best; m_Half = half; m_HasField = true; } Setup(hill ? "Hill" : "Field", FormattableString.Invariant($"{best.x:0}, {best.z:0}, {Range(city, best, hill ? kHill : half):0} m up and down, {half:0} m free each way")); if (m_Order.mine) yield break;
                // Making the field flat can reach the edge of what was noted of the hill, so that is noted again.
                if (!hill) { yield return Flatten(least); m_FieldLand = Noted(m_Field, m_Half + kRim); } if (m_HasHill) m_HillLand = Noted(m_Hill, 1300); yield break;
            }
            throw new InvalidOperationException("no empty and dry place was found");
        }

        private const double kRim = 200;

        /// <summary>Makes the field flat. On hilly land the game refuses roads for the land's sake, and that says nothing about the mod. Only in the test's own city.</summary>
        private IEnumerator Flatten(double before)
        {
            var city = Here; var all = new List<double>(); for (double x = -m_Half; x <= m_Half; x += 100) for (double z = -m_Half; z <= m_Half; z += 100) all.Add(city.Ground(m_Field + new V(x, z))); all.Sort(); double level = all[all.Count / 2], full = m_Half + 60, end = full + kRim;
            int changed = Digging.Change(World, m_Field - new V(end, end), m_Field + new V(end, end), (p, now) => { var d = p - m_Field; double out_ = Math.Max(Math.Abs(d.x), Math.Abs(d.z)), k = Math.Max(0, Math.Min(1, (out_ - full) / kRim)); k = k * k * (3 - 2 * k); return level + (now - level) * k; });
            // The game reads the new heights back a few frames later.
            yield return Until(() => Range(Here, m_Field, m_Half) < 2, 20); yield return Frames(30); double left = Range(Here, m_Field, m_Half); Setup("Field made flat", FormattableString.Invariant($"{changed} places changed, {left:0.0} m up and down is left"));
            if (left > 25) Mod.log.Warn("Test: the field is still hilly, so what the game refuses for the slope says nothing about the mod");
        }

        /// <summary>How far the ground goes up and down there. Too much to use when there is water or a road.</summary>
        private double Range(City city, V c, double half)
        {
            double lo = 1e9, hi = -1e9; for (double x = -half; x <= half; x += 150) for (double z = -half; z <= half; z += 150) { var p = c + new V(x, z); if (city.Water(p) != null) return 1e9; double y = city.Ground(p); lo = Math.Min(lo, y); hi = Math.Max(hi, y); }
            return Free(city, c, half) ? hi - lo : 1e9;
        }

        /// <summary>No road, railway or power line there. The legs of a large interchange reach further than the hill, and one pylon in their way had nearly every type refused.</summary>
        private static bool Free(City city, V c, double half) { V from = c - new V(half, half), to = c + new V(half, half); return city.Near(from, to).Count == 0 && !city.PowerLine(from, to); }

        // ---- the tool ----

        private IEnumerator Pick(Catalog.Tile tile)
        {
            var prefabs = World.GetOrCreateSystemManaged<PrefabSystem>(); if (!prefabs.TryGetPrefab(new PrefabID(nameof(InterchangePrefab), tile.Prefab), out var p)) throw new InvalidOperationException("no tile " + tile.Prefab);
            m_Angle = 55; m_Framed = null; m_Hand = new Hand(); m_Tool.hand = tile == Catalog.Clean ? null : m_Hand; if (!m_Tools.ActivatePrefabTool(p)) throw new InvalidOperationException("the game did not start the tool for " + tile.Prefab); yield return Frames(3); if (tile != Catalog.Clean) m_Tool.Renew();
        }
        private IEnumerator Pick(string type) => Pick(Catalog.Tiles.First(t => t.type == type));

        private P Ground(V p) => new P(p, Here.Ground(p));

        /// <summary>Points at a place and waits for the answer. first: seconds until something was shown.</summary>
        private IEnumerator Aim(V p) { if (!m_Order.mine && m_Framed == null) Turn(p, 900, m_Angle); m_Hand.over = null; m_Hand.at = Ground(p); yield return Frames(2); yield return Rest(); }

        private float m_First, m_Took;
        /// <summary>Waits until the tool has its answer, and it has stayed the same for some frames.</summary>
        private IEnumerator Rest(float most = 60)
        {
            float from = Now; m_First = -1; int still = 0; Drawn last = null;
            while (Now - from < most) { yield return null; if (m_First < 0 && m_Tool.Shown) m_First = Now - from; still = m_Tool.Rests && m_Tool.Plan == last ? still + 1 : 0; last = m_Tool.Plan; if (still > 12) break; }
            m_Took = Now - from; if (!m_Order.mine && !m_Hand.held && m_Tool.Plan != null && (m_Tool.Plan != m_Framed || m_Angle != m_FramedAt)) { Frame(m_Tool.Plan, m_Angle); yield return Frames(3); }
        }

        /// <summary>What stands on the screen, as numbers.</summary>
        private JObject Told()
        {
            var plan = m_Tool.Plan; var o = new JObject { ["first_s"] = Math.Round(m_First, 2), ["took_s"] = Math.Round(m_Took, 2) }; if (m_Tool.Refused != null) o["refused"] = m_Tool.Refused.said ?? m_Tool.Refused.title; if (plan == null) return o;
            o["type"] = plan.type; o["across_m"] = Math.Round(plan.across); o["top_m"] = Math.Round(plan.top, 1); o["roads"] = plan.roads.Count; o["replaces"] = plan.remove.Count; o["price"] = m_Tool.Price; o["buildable"] = m_Tool.Buildable; o["red"] = m_Tool.Red(); if (plan.Broken) o["breaks"] = new JArray(plan.breaks);
            var marked = m_Tool.Marked(); if (marked.Count > 0) o["errors"] = new JArray(marked.Take(12).Select(m => FormattableString.Invariant($"{m.Key} at {m.Value.x - plan.aim.at.x:0},{m.Value.z - plan.aim.at.z:0}, {m.Value.y - plan.aim.ground:0} m up")));
            // The roads where something is refused, with all that it takes to work out the joint again.
            if (marked.Count > 0) o["roads there"] = new JArray(plan.roads.Where(r => { var c = new Curved(r.curve[0], r.curve[1], r.curve[2], r.curve[3]); return marked.Any(m => c.Distance(new V(m.Value.x, m.Value.z), out _) < 25); }).Take(24).Select(r => $"{r.track}, {r.prefab}, {r.from} > {r.to}: " + string.Join(" ", r.curve.Select(p => FormattableString.Invariant($"{p.x - plan.aim.at.x:0.0},{p.z - plan.aim.at.z:0.0},{p.y - plan.aim.ground:0.0}")))));
            o["used"] = JObject.FromObject(plan.used.ToDictionary(u => u.Key, u => Math.Round(u.Value, 1))); return o;
        }

        private static string Why(JObject told) => told["errors"] != null ? string.Join("; ", told["errors"].Take(3)) : (string)told["refused"] ?? "no answer in time";

        // ---- pictures ----

        private int m_Shots;

        /// <summary>A picture of the whole screen, panels and all. angle: 90 is from straight above.</summary>
        private IEnumerator Shot(string what, V at, double zoom, double angle = 55, float wait = 1.2f)
        {
            if (m_Order.Few && m_To.group != "first" && !m_To.Doubt && (m_Tool.Plan == null || m_Tool.Buildable && !m_Tool.Plan.Broken)) yield break;
            Turn(at, zoom, angle); yield return Wait(wait); yield return Windows(); Hide(true); yield return Frames(3); string file = $"{++m_Shots:000}-{Results.File_(m_To.group + " " + m_To.name + " " + what)}.jpg"; var done = new TaskCompletionSource<byte[]>(); GameManager.instance.StartCoroutine(Capture(1600, done));
            yield return Until(() => done.Task.IsCompleted, 10); Hide(false); if (!done.Task.IsCompleted || done.Task.IsFaulted) { m_To.Add("picture " + what, Results.kLook, "there is none: " + (done.Task.Exception?.InnerException?.Message ?? "it took too long")); yield break; }
            File.WriteAllBytes(Path.Combine(m_To.folder, file), done.Task.Result); m_To.Add("picture " + what, Results.kPass, file);
        }

        /// <summary>A picture of this whole interchange, from as far away as its size needs.</summary>
        private IEnumerator Shot(string what, Drawn plan, double angle = 55, float wait = 1.2f) { if (plan != null) Frame(plan, angle); return Shot(what, m_Field, 0, angle, wait); }

        private Drawn m_Framed;
        private double m_FramedAt;
        /// <summary>How the camera looks down while a case runs.</summary>
        private double m_Angle = 55;

        /// <summary>Moves the camera so that the whole interchange is in sight beside the panels. New highways go on far beyond it and are cut off.</summary>
        private void Frame(Drawn plan, double angle)
        {
            double reach = Math.Max(plan.across, Math.Max(plan.width, plan.depth)) / 2 * 1.05; var at = plan.aim.at; var all = plan.roads.SelectMany(x => new[] { x.curve[0], new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]).At(0.5), x.curve[3] }).Where(p => (p.Flat - at).Length <= reach).ToList();
            if (m_Tool.Opened) all.AddRange(m_Tool.Handles.Select(h => h.at).Where(p => (p.Flat - at).Length <= 2 * reach)); if (all.Count == 0) all.Add(Ground(at)); var eye = Camera.main;
            var lens = new Lens { pitch = angle, view = eye?.fieldOfView ?? 40, aspect = eye?.aspect ?? 16 / 9.0 }; if (m_Tool.Opened) lens.left = -0.44; lens.Fit(all, Ground(at).y); m_Framed = plan; m_FramedAt = angle; Turn(lens.pivot.Flat, lens.zoom, angle);
        }

        /// <summary>A zoom of 0 leaves the camera where it is.</summary>
        private void Turn(V at, double zoom, double angle)
        {
            if (zoom <= 0) return; var cam = World.GetOrCreateSystemManaged<CameraUpdateSystem>().gamePlayController; if (cam == null) return; var p = Ground(at); cam.pivot = new Vector3((float)p.x, (float)p.y, (float)p.z); cam.angle = new float2(20f, (float)angle); cam.zoom = (float)zoom;
        }

        /// <summary>As Subcontractor's screenshots, which work in the game: the back buffer is upside down on Direct3D, and the JPEG needs rows from below.</summary>
        private static IEnumerator Capture(int width, TaskCompletionSource<byte[]> done)
        {
            yield return new WaitForEndOfFrame(); RenderTexture full = null, small = null;
            try
            {
                int w = Math.Min(width, Screen.width), h = Math.Max(1, w * Screen.height / Screen.width); full = RenderTexture.GetTemporary(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32); ScreenCapture.CaptureScreenshotIntoRenderTexture(full);
                small = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32); if (SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(full, small, new Vector2(1, -1), new Vector2(0, 1)); else Graphics.Blit(full, small); var target = small; small = null;
                AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32, r =>
                {
                    try { if (r.hasError) throw new InvalidOperationException("the picture could not be read back"); done.TrySetResult(ImageConversion.EncodeArrayToJPG(r.GetData<byte>().ToArray(), GraphicsFormat.R8G8B8A8_SRGB, (uint)w, (uint)h, 0, 80)); }
                    catch (Exception e) { done.TrySetException(e); } finally { RenderTexture.ReleaseTemporary(target); }
                });
            }
            catch (Exception e) { done.TrySetException(e); }
            finally { if (full != null) RenderTexture.ReleaseTemporary(full); if (small != null) RenderTexture.ReleaseTemporary(small); }
        }

        /// <summary>Runs a line of script in the game's panels. False when that is not possible.</summary>
        private static bool Script(string js) { try { GameManager.instance.userInterface.view.View.ExecuteScript(js); return true; } catch (Exception e) { Mod.log.Warn("Test, script in the panels: " + e.Message); return false; } }
    }
}
