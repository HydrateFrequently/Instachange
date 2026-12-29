using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Game.Input;
using Game.Tools;
using Instachange;
using RampSolver;
using Unity.Mathematics;
using UnityEngine;

/// <summary>Somebody at the mouse and the panel of the real tool, frame after frame.</summary>
internal sealed class Player
{
    public readonly InterchangeTool tool = new InterchangeTool(); public readonly PanelSystem panel; private readonly InterchangeTooltips m_Tips; public readonly FakeCity city; private const BindingFlags kAll = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    /// <summary>A private field of the tool.</summary>
    public T Get<T>(string name) => (T)typeof(InterchangeTool).GetField(name, kAll).GetValue(tool);
    private bool Has(string name) { var f = typeof(InterchangeTool).GetField(name, kAll); return f != null && f.GetValue(tool) != null; }
    private bool Settled { get { var x = typeof(InterchangeTool).GetProperty("Settled", kAll); return x == null ? !Get<bool>("m_Relax") && !Get<Planner>("m_Planner").Busy : (bool)x.GetValue(tool); } }
    public void Put(string name, object v) => typeof(InterchangeTool).GetField(name, kAll).SetValue(tool, v);
    public void Call(string name) => typeof(InterchangeTool).GetMethod(name, kAll, null, Type.EmptyTypes, null).Invoke(tool, null);
    /// <summary>What the panel is told now.</summary>
    public string State => (string)typeof(PanelSystem).GetMethod("State", kAll).Invoke(panel, null);
    public Choice Choice => tool.choice; public double away = 1100;
    /// <summary>Which plans the game takes. It says so only some frames after it was shown.</summary>
    public Func<Drawn, bool> takes = p => true;
    public double last, worst; public int frames;

    public Player(FakeCity city)
    {
        this.city = city; Stage.city = city; Solving.game = city; Stage.log.Clear(); Stage.tight = false; Sheet.Tight = false; Solving.warn = m => Mod.log.Warn(m); Unity.Entities.World.One = new Unity.Entities.World(); var all = typeof(Unity.Entities.World).GetField("m_All", kAll); ((Dictionary<Type, object>)all.GetValue(Unity.Entities.World.One))[typeof(InterchangeTool)] = tool;
        Keys(false, false); InputManager.instance.mousePosition = default; tool.Create(); panel = Unity.Entities.World.One.GetOrCreateSystemManaged<PanelSystem>(); m_Tips = Unity.Entities.World.One.GetOrCreateSystemManaged<InterchangeTooltips>(); ToolBaseSystem.s_Tools.activeTool = tool; tool.takes = () => { var p = Get<Drawn>("m_Preview"); return p == null || !p.Broken && takes(p); };
        Unity.Entities.World.One.GetOrCreateSystemManaged<UndoSystem>().back = e => { }; tool.TrySetPrefab(Game.Prefabs.PrefabSystem.all.Values.First()); tool.Begin();
    }

    public string Pick(string type) { tool.TrySetPrefab(Game.Prefabs.PrefabSystem.all[Catalog.Of(type).Prefab]); return type; }
    public void Frame()
    {
        double t = UnityEngine.Time.realtimeSinceStartup; tool.Frame(); panel.Frame(); m_Tips.Frame(); tool.applyAction.was = tool.applyAction.pressed; tool.secondaryApplyAction.was = tool.secondaryApplyAction.pressed; OptionsPage.FreezePressed = false; frames++;
        if (Get<Planner>("m_Planner").Refused?.said is string no && !said.Contains(no)) said.Add(no);
        if (s_Trace) { string now = Why; if (m_Told.Count == 0 || m_Told.Last() != now) { m_Told.Add(now); if (m_Told.Count > 30) m_Told.RemoveAt(0); } if (tool.Placed && tool.Fresh && Get<Drawn.Handle?>("m_Dragged") == null && !Get<Planner>("m_Planner").Busy && !Get<bool>("m_Relax") && tool.Plan == null && tool.Refused == null) { if (++m_Dead == 3) Console.WriteLine("DEAD\n" + string.Join("\n", m_Told)); } else m_Dead = 0; }
        if (ToolBaseSystem.s_Tools.activeTool != tool) throw new Exception("the tool has given up");
        last = UnityEngine.Time.realtimeSinceStartup - t; worst = Math.Max(worst, last); if (tool.applyMode == ApplyMode.Apply) Built?.Invoke(); Thread.Sleep(6);
    }
    private static readonly bool s_Trace = Environment.GetEnvironmentVariable("TRACE") != null; private readonly List<string> m_Told = new List<string>(); private int m_Dead;
    /// <summary>Why something was refused on the way, each once.</summary>
    public readonly List<string> said = new List<string>();
    public Action Built;
    public void Run(double seconds) { double end = UnityEngine.Time.realtimeSinceStartup + seconds; while (UnityEngine.Time.realtimeSinceStartup < end) Frame(); }
    public void Run(int n) { for (int i = 0; i < n; i++) Frame(); }

    // ---- the mouse ----

    public void Keys(bool shift, bool ctrl) { UnityEngine.InputSystem.Keyboard.current.shiftKey.isPressed = shift; UnityEngine.InputSystem.Keyboard.current.ctrlKey.isPressed = ctrl; }
    public void See(V at) => Camera.main.Look(at, city.Ground(at), away, 1.05);
    public static V Screen(P p) { var s = Camera.main.WorldToScreenPoint(Definitions.To(p)); return new V(s.x, s.y); }
    /// <summary>The mouse is at this pixel, and hits the ground there.</summary>
    public void Point(V pixel)
    {
        InputManager.instance.mousePosition = new Vector3((float)pixel.x, (float)pixel.z, 0); var eye = Camera.main; Vector3 from = eye.transform.position, way = eye.ScreenToWorldPoint(new Vector3((float)pixel.x, (float)pixel.z, 1)) - from; if (way.y > -0.05f) { tool.ray = null; return; }
        double f = 0; for (int i = 0; i < 30; i++) { var p = from + way * (float)f; double next = (city.Ground(new V(p.x, p.z)) - from.y) / way.y; if (Math.Abs(next - f) < 1e-3) { f = next; break; } f = next; } var q = from + way * (float)f; tool.ray = new V(q.x, q.z);
    }
    public void Over(V at) => Point(Screen(new P(at, city.Ground(at))));
    public void Hold(bool down) { tool.applyAction.pressed = down; UnityEngine.InputSystem.Mouse.current.leftButton.isPressed = down; }
    public void Click() { Hold(true); Frame(); Hold(false); Frame(); }

    // ---- what it waits for ----

    public bool Searching => tool.Searching || !Settled || Get<bool>("m_Relax") || Has("m_Reached") || Choice.Switching || tool.Plan != null && !tool.Shown;
    /// <summary>Until nothing changes any more. False when that takes too long.</summary>
    public bool Rest(double most = 25)
    {
        double end = UnityEngine.Time.realtimeSinceStartup + most; int calm = 0; while (UnityEngine.Time.realtimeSinceStartup < end) { Frame(); if (Searching) calm = 0; else if (++calm > 12) return true; } return false;
    }
    public string Wait => $"searching {tool.Searching}, settled {Settled}, relax {Get<bool>("m_Relax")}, reached {Has("m_Reached")}, switching {Choice.Switching}, fresh {tool.Fresh}, shown {tool.Shown}, plan {tool.Plan?.type}, refused {tool.Refused?.said}";
    /// <summary>What keeps it from being built.</summary>
    public string Why => $"[raw refused {Get<Planner>("m_Planner").Refused?.title}/{Get<Planner>("m_Planner").Refused?.said}, near {Get<Planner>("m_Planner").Near?.type}, trials now {Get<Trials>("m_Trials").Now?.type} done {Get<Trials>("m_Trials").Done} plans {Get<Trials>("m_Trials").Plans.Count} stuck {Get<Trials>("m_Trials").Stuck}, holds {Choice.Holds}, , last {tool.Last?.type}] plan {tool.Plan?.type}, broken {tool.Plan?.Broken}, joined {tool.Plan?.joined}, limit {(tool.Plan == null ? null : Caution.Limit(tool.Plan, Choice.Locked))}, {Wait}, preview {(Get<Drawn>("m_Preview") == tool.Plan)}, frames {Get<int>("m_Frames")}, ditch wet {Get<bool>("m_Wet")}, trouble {string.Join("; ", tool.Plan?.faults ?? new List<string>())}";
    public bool Good => tool.Plan != null && !tool.Plan.Broken && tool.Buildable;

    /// <summary>Puts it down at a place. False when it can't be.</summary>
    public bool Place(V at) { See(at); Over(at + new V(60, 0)); Run(3); Over(at); Rest(); if (!tool.CanPlace) return false; Click(); Rest(); return tool.Placed; }

    /// <summary>The points that can be taken, with where they stand on the screen.</summary>
    public List<Drawn.Handle> Points() => Get<List<Drawn.Handle>>("m_Handles");
    public V Stands(Drawn.Handle h) { var s = typeof(InterchangeTool).GetMethod("Stands", kAll).Invoke(tool, new object[] { h }); return (V)s.GetType().GetField("at").GetValue(s); }
    /// <summary>Takes a point and goes with it by so many metres on the ground, in some seconds. False when it was not caught.</summary>
    public bool Pull(Drawn.Handle h, V by, double seconds, bool shift = false, bool drop = true)
    {
        Point(Stands(h)); Run(8); Point(Stands(h)); Run(2); Keys(shift, false); Run(1); Hold(true); Frame(); if (Get<Drawn.Handle?>("m_Dragged") == null) { Hold(false); Keys(false, false); Frame(); return false; }
        V from = tool.ray ?? h.at.Flat; double t0 = UnityEngine.Time.realtimeSinceStartup; while (true) { double f = seconds <= 0 ? 1 : Math.Min(1, (UnityEngine.Time.realtimeSinceStartup - t0) / seconds); Over(from + by * f); Frame(); if (f >= 1) break; } if (drop) { Hold(false); Frame(); Keys(false, false); } return true;
    }
    public List<Drawn.Arrow> Arrows() => Get<List<Drawn.Arrow>>("m_Arrows");
    public bool Arrow(Drawn.Arrow a) { var m = Arrows3D.Middle(a, Camera.main); var s = Camera.main.WorldToScreenPoint(m); Point(new V(s.x, s.y)); Run(8); a = Arrows().FirstOrDefault(x => x.Same(a)); if (a.at.Equals(default(P))) return false; m = Arrows3D.Middle(a, Camera.main); s = Camera.main.WorldToScreenPoint(m); Point(new V(s.x, s.y)); Run(2); if (!tool.OverArrow(out _)) return false; Click(); return true; }
    public List<string> Trouble() { lock (Stage.log) { var r = Stage.log.Where(l => !l.StartsWith("info")).ToList(); Stage.log.RemoveAll(l => !l.StartsWith("info")); return r; } }
}
