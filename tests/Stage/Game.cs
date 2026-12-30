// A stand-in for the few parts of the game and of Unity that InterchangeTool.cs and Panels.cs use, so that the real tool runs outside the game. Only what they touch, and only as far as they need it.
using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using RampSolver;

namespace Unity.Mathematics
{
    public struct float2 { public float x, y; public float2(float x, float y) { this.x = x; this.y = y; } public static float2 operator -(float2 a, float2 b) => new float2(a.x - b.x, a.y - b.y); }
    public struct float3
    {
        public float x, y, z; public float3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } public float2 xy => new float2(x, y);
        public static float3 operator +(float3 a, float3 b) => new float3(a.x + b.x, a.y + b.y, a.z + b.z); public static float3 operator -(float3 a, float3 b) => new float3(a.x - b.x, a.y - b.y, a.z - b.z); public static float3 operator -(float3 a) => new float3(-a.x, -a.y, -a.z);
        public static float3 operator *(float3 a, float b) => new float3(a.x * b, a.y * b, a.z * b); public static float3 operator *(float b, float3 a) => a * b; public static float3 operator /(float3 a, float b) => a * (1 / b);
    }
    public static class math
    {
        public static float distance(float2 a, float2 b) => MathF.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y)); public static float distance(float3 a, float3 b) => length(a - b); public static float length(float3 a) => MathF.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z);
        public static float tan(float x) => MathF.Tan(x); public static float radians(float x) => x * MathF.PI / 180; public static float3 normalize(float3 a) => a / length(a); public static float3 normalizesafe(float3 a, float3 or) => length(a) < 1e-6f ? or : normalize(a);
        public static float2 round(float2 a) => new float2(MathF.Round(a.x), MathF.Round(a.y)); public static float max(float a, float b) => MathF.Max(a, b); public static float min(float a, float b) => MathF.Min(a, b);
    }
}
namespace Unity.Jobs { public struct JobHandle { public void Complete() { } } }
namespace Unity.Collections
{
    public enum Allocator { Temp }
    public struct NativeArray<T> : IDisposable, IEnumerable<T> { public T[] all; public int Length => all?.Length ?? 0; public void Dispose() { } public IEnumerator<T> GetEnumerator() => (all ?? new T[0]).AsEnumerable().GetEnumerator(); System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
}
namespace Unity.Entities
{
    public struct Entity { public int Index, Version; public static Entity Null => default; public static bool operator ==(Entity a, Entity b) => a.Index == b.Index && a.Version == b.Version; public static bool operator !=(Entity a, Entity b) => !(a == b); }
    public struct ComponentType { public Type type; public static ComponentType ReadOnly<T>() => new ComponentType { type = typeof(T) }; public static ComponentType Exclude<T>() => default; }
    public struct EntityQuery : IDisposable { public Func<Entity[]> all; public void Dispose() { } public Unity.Collections.NativeArray<Entity> ToEntityArray(Unity.Collections.Allocator a) => new Unity.Collections.NativeArray<Entity> { all = all?.Invoke() }; }
    public struct EntityManager { public T GetComponentData<T>(Entity e) where T : struct => default; public bool HasComponent<T>(Entity e) => false;
        /// <summary>For the road menu: every group but a menu counts as a category, whatever its type, and a group holds what names it.</summary>
        public EntityQuery CreateEntityQuery(params ComponentType[] c) => new EntityQuery { all = () => c.Any(x => x.type == typeof(Game.Prefabs.UIAssetCategoryData)) ? Of(p => p is Game.Prefabs.UIGroupPrefab && !(p is Game.Prefabs.UIAssetMenuPrefab)) : new Entity[0] };
        public Unity.Collections.NativeArray<T> GetBuffer<T>(Entity e, bool read) { var group = Game.Prefabs.PrefabSystem.made[e.Index - 1]; return new Unity.Collections.NativeArray<T> { all = Of(p => p is Game.Prefabs.UIAssetCategoryPrefab c && c.m_Menu == group || p.TryGet<Game.Prefabs.UIObject>(out var u) && u.m_Group == group).Select(x => (T)(object)new Game.Prefabs.UIGroupElement { m_Prefab = x }).ToArray() }; }
        private static Entity[] Of(Func<Game.Prefabs.PrefabBase, bool> which) => Game.Prefabs.PrefabSystem.made.Select((p, i) => new { p, i }).Where(x => which(x.p)).Select(x => new Entity { Index = x.i + 1 }).ToArray();
    }
    public struct EntityCommandBuffer { }
    public abstract class ComponentSystemBase
    {
        public World World => World.One; public EntityManager EntityManager => default; public bool Enabled = true;
        protected virtual void OnCreate() { } protected virtual void OnDestroy() { } protected virtual void OnStartRunning() { } protected virtual void OnStopRunning() { }
        internal void Create() => OnCreate(); internal void Begin() => OnStartRunning(); internal void End() => OnStopRunning(); internal void Destroy() => OnDestroy();
    }
    public sealed class World
    {
        public static World One = new World(); private readonly Dictionary<Type, object> m_All = new Dictionary<Type, object>();
        public T GetOrCreateSystemManaged<T>() where T : class, new() { if (!m_All.TryGetValue(typeof(T), out var s)) { m_All[typeof(T)] = s = new T(); if (s is ComponentSystemBase c) c.Create(); } return (T)s; }
    }
}
namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } public static implicit operator Vector3(Unity.Mathematics.float3 a) => new Vector3(a.x, a.y, a.z); public static implicit operator Unity.Mathematics.float3(Vector3 a) => new Unity.Mathematics.float3(a.x, a.y, a.z);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); public static Vector3 operator *(Vector3 a, float b) => new Vector3(a.x * b, a.y * b, a.z * b);
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z; public static float Distance(Vector3 a, Vector3 b) => MathF.Sqrt(Dot(a - b, a - b));
    }
    public struct Color { public float r, g, b, a; public Color(float r, float g, float b, float a = 1) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public static class Mathf { public static float Clamp01(float x) => Math.Clamp(x, 0, 1); public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t); }
    public static class Screen { public static int width = 1920, height = 1080; }
    public static class Time { private static readonly System.Diagnostics.Stopwatch s_Watch = System.Diagnostics.Stopwatch.StartNew(); public static float realtimeSinceStartup => (float)s_Watch.Elapsed.TotalSeconds + 10; public static int frameCount; }
    /// <summary>The eye: it looks down at an angle, to the north.</summary>
    public sealed class Camera
    {
        public sealed class Place { public Vector3 position, forward, up, right; }
        public static Camera main = new Camera(); public Place transform = new Place(); public float fieldOfView = 60;
        public void Look(V at, double ground, double away, double tilt)
        {
            float c = (float)Math.Cos(tilt), s = (float)Math.Sin(tilt); transform.forward = new Vector3(0, -s, c); transform.up = new Vector3(0, c, s); transform.right = new Vector3(1, 0, 0);
            transform.position = new Vector3((float)at.x, (float)ground, (float)at.z) - transform.forward * (float)away;
        }
        private float Wide => Screen.height / 2f / MathF.Tan(fieldOfView * MathF.PI / 360);
        public Vector3 WorldToScreenPoint(Vector3 p) { var d = p - transform.position; float z = Vector3.Dot(d, transform.forward), k = Wide / (z == 0 ? 1e-6f : z); return new Vector3(Screen.width / 2f + Vector3.Dot(d, transform.right) * k, Screen.height / 2f + Vector3.Dot(d, transform.up) * k, z); }
        public Vector3 ScreenToWorldPoint(Vector3 s) { float k = s.z / Wide; return transform.position + transform.forward * s.z + transform.right * ((s.x - Screen.width / 2f) * k) + transform.up * ((s.y - Screen.height / 2f) * k); }
    }
}
namespace UnityEngine.InputSystem
{
    public sealed class Button { public bool isPressed, wasPressedThisFrame; }
    public sealed class Keyboard { public static Keyboard current = new Keyboard(); public Button shiftKey = new Button(), ctrlKey = new Button(); }
    public sealed class Mouse { public static Mouse current = new Mouse(); public Button leftButton = new Button(); }
}
namespace Colossal.Mathematics { public struct Bezier4x3 { public Unity.Mathematics.float3 a, b, c, d; } public static class Line3 { public struct Segment { public Unity.Mathematics.float3 a, b; public Segment(Unity.Mathematics.float3 a, Unity.Mathematics.float3 b) { this.a = a; this.b = b; } } } }
namespace Game.Buildings { public struct Building { } }
namespace Game.City { }
namespace Game.Common { public struct Deleted { } public struct RaycastHit { public Unity.Mathematics.float3 m_HitPosition; } public enum RaycastFlags { DebugDisable = 1, UIDisable = 2, SubElements = 4, FreeCameraDisable = 8 } public enum TypeMask { Terrain = 1, Net = 2 } }
namespace Game.Input
{
    public sealed class ProxyAction { public bool shouldBeEnabled, pressed, was; public bool IsPressed() => pressed; public bool WasPressedThisFrame() { asked?.Invoke(); return pressed && !was; } /// <summary>The tool asks this in each frame, after it has looked for news of the solver.</summary>
        public System.Action asked; }
    public sealed class InputManager { public static InputManager instance = new InputManager(); public UnityEngine.Vector3 mousePosition; public bool mouseOnScreen = true; }
}
namespace Game.Net { public enum Layer { Road = 1 } public sealed class NodeReductionSystem : Unity.Entities.ComponentSystemBase { } }
namespace Game.Notifications { public struct Icon { } }
namespace Game.Prefabs
{
    public class ComponentBase { } public struct PrefabRef { public Unity.Entities.Entity m_Prefab; } public struct SpawnableBuildingData { }
    public class PrefabBase
    {
        public string name; private readonly List<ComponentBase> m_Parts = new List<ComponentBase>();
        public static T Create<T>(string name) where T : PrefabBase, new() => new T { name = name }; public T AddComponent<T>() where T : ComponentBase, new() { var c = new T(); m_Parts.Add(c); return c; } public bool TryGet<T>(out T part) where T : ComponentBase => (part = m_Parts.OfType<T>().FirstOrDefault()) != null;
    }
    public sealed class RoadPrefab : PrefabBase { } public class UIGroupPrefab : PrefabBase { } public sealed class UIAssetMenuPrefab : UIGroupPrefab { } public sealed class UIAssetCategoryPrefab : UIGroupPrefab { public UIAssetMenuPrefab m_Menu; }
    public sealed class UIObject : ComponentBase { public UIGroupPrefab m_Group; public int m_Priority; public string m_Icon; } public sealed class Unlockable : ComponentBase { public PrefabBase[] m_RequireAll, m_RequireAny; public bool m_IgnoreDependencies; }
    public struct UIAssetCategoryData { } public struct UIGroupElement { public Unity.Entities.Entity m_Prefab; }
    public struct PrefabID { public string name; public PrefabID(string type, string name) { this.name = name; } }
    public sealed class PrefabSystem
    {
        public static readonly Dictionary<string, PrefabBase> all = Catalog.Tiles.ToDictionary(t => t.Prefab, t => (PrefabBase)new InterchangePrefab { name = t.Prefab, tile = t }); public bool TryGetPrefab(PrefabID id, out PrefabBase p) => all.TryGetValue(id.name, out p);
        /// <summary>Those with an entity, in order: the first has number 1.</summary>
        public static readonly List<PrefabBase> made = new List<PrefabBase>(); public Unity.Entities.EntityManager EntityManager => default;
        public bool AddPrefab(PrefabBase p) { made.Add(p); all[p.name] = p; return true; } public Unity.Entities.Entity GetEntity(PrefabBase p) => new Unity.Entities.Entity { Index = made.IndexOf(p) + 1 };
        /// <summary>To let it fail.</summary>
        public static Action reads = () => { };
        /// <summary>As the game does it: true also for a prefab of another type, with null.</summary>
        public bool TryGetPrefab<T>(Unity.Entities.Entity e, out T p) where T : PrefabBase { p = null; reads(); if (e.Index < 1 || e.Index > made.Count) return false; p = made[e.Index - 1] as T; return true; }
    }
}
namespace Game { public abstract class GameSystemBase : Unity.Entities.ComponentSystemBase { protected virtual void OnUpdate() { } internal void Frame() => OnUpdate(); } }
namespace Game.SceneFlow { public sealed class GameManager { public static GameManager instance = new GameManager(); public Colossal.Localization.LocalizationManager localizationManager = new Colossal.Localization.LocalizationManager(); } }
namespace Colossal.Localization { public sealed class MemorySource { public MemorySource(Dictionary<string, string> d) { } } public sealed class LocalizationManager { public string[] GetSupportedLocales() => new string[0]; public void AddSource(string l, MemorySource s) { } } }
namespace Game.Rendering
{
    public sealed class OverlayRenderSystem
    {
        [Flags] public enum StyleFlags { Projected = 1 }
        public struct Buffer
        {
            public static int drawn; private static void Good(params Unity.Mathematics.float3[] all) { drawn++; foreach (var p in all) if (!float.IsFinite(p.x) || !float.IsFinite(p.y) || !float.IsFinite(p.z)) throw new InvalidOperationException("something is drawn at a place that is none"); }
            public static int red; public void DrawCurve(UnityEngine.Color c, Colossal.Mathematics.Bezier4x3 b, float w) { if (c.r > 0.9f && c.g < 0.5f) red++; Good(b.a, b.b, b.c, b.d); } public void DrawCurve(UnityEngine.Color c, UnityEngine.Color e, float o, StyleFlags f, Colossal.Mathematics.Bezier4x3 b, float w) => Good(b.a, b.b, b.c, b.d);
            public void DrawDashedCurve(UnityEngine.Color c, Colossal.Mathematics.Bezier4x3 b, float w, float d, float g) => Good(b.a, b.b, b.c, b.d);
            public void DrawLine(UnityEngine.Color c, Colossal.Mathematics.Line3.Segment s, float w) => Good(s.a, s.b); public void DrawLine(UnityEngine.Color c, UnityEngine.Color e, float o, StyleFlags f, Colossal.Mathematics.Line3.Segment s, float w, Unity.Mathematics.float2 r) => Good(s.a, s.b);
            public void DrawDashedLine(UnityEngine.Color c, Colossal.Mathematics.Line3.Segment s, float w, float d, float g) => Good(s.a, s.b);
            public void DrawCircle(UnityEngine.Color c, Unity.Mathematics.float3 p, float d) => Good(p); public void DrawCircle(UnityEngine.Color c, UnityEngine.Color e, float o, StyleFlags f, Unity.Mathematics.float2 r, Unity.Mathematics.float3 p, float d) { points++; Good(p); } public static int points;
        }
        public Buffer GetBuffer(out Unity.Jobs.JobHandle deps) { deps = default; return default; }
    }
}
namespace Game.Tools
{
    [Flags] public enum TempFlags { Create = 1, Delete = 2, Modify = 4, Replace = 8, Upgrade = 16, RemoveCost = 32, Cancel = 64 } public struct Temp { public TempFlags m_Flags; public int m_Cost; } public struct Warning { }
    public enum ApplyMode { None, Clear, Apply }
    public sealed class ToolOutputBarrier { public Unity.Entities.EntityCommandBuffer CreateCommandBuffer() => default; } public sealed class NetToolSystem { public float elevationStep = 10; }
    public sealed class ToolRaycastSystem { public Game.Common.TypeMask typeMask; public Game.Net.Layer netLayerMask; public Game.Common.RaycastFlags raycastFlags; }
    public sealed class DefaultToolSystem : ToolBaseSystem { public override string toolID => ""; public override Game.Prefabs.PrefabBase GetPrefab() => null; public override bool TrySetPrefab(Game.Prefabs.PrefabBase p) => false; protected override Unity.Jobs.JobHandle OnUpdate(Unity.Jobs.JobHandle d) => d; }
    public sealed class ToolSystem { public ToolBaseSystem activeTool; public Action<Game.Prefabs.PrefabBase> EventPrefabChanged; }
    public abstract class ToolBaseSystem : Unity.Entities.ComponentSystemBase
    {
        public static ToolSystem s_Tools = new ToolSystem(); protected ToolSystem m_ToolSystem => s_Tools; protected DefaultToolSystem m_DefaultToolSystem => World.GetOrCreateSystemManaged<DefaultToolSystem>(); public ToolRaycastSystem m_ToolRaycastSystem = new ToolRaycastSystem();
        public Game.Input.ProxyAction applyAction = new Game.Input.ProxyAction(), secondaryApplyAction = new Game.Input.ProxyAction(); public ApplyMode applyMode;
        public abstract string toolID { get; } public abstract Game.Prefabs.PrefabBase GetPrefab(); public abstract bool TrySetPrefab(Game.Prefabs.PrefabBase prefab); protected abstract Unity.Jobs.JobHandle OnUpdate(Unity.Jobs.JobHandle deps); public virtual void InitializeRaycast() { }
        protected Unity.Entities.EntityQuery GetDefinitionQuery() => default; protected Unity.Entities.EntityQuery GetEntityQuery(params Unity.Entities.ComponentType[] c) => default; protected Unity.Jobs.JobHandle DestroyDefinitions(Unity.Entities.EntityQuery q, ToolOutputBarrier b, Unity.Jobs.JobHandle d) => d;
        /// <summary>What the mouse hits on the ground, or null beside the map, and the game's word on the plan that is shown.</summary>
        public V? ray; public bool stale; public Func<bool> takes = () => true; protected bool GetAllowApply() => takes();
        protected bool GetRaycastResult(out Unity.Entities.Entity e, out Game.Common.RaycastHit hit, out bool changed) { e = default; hit = default; changed = stale; stale = false; if (ray == null) return false; hit.m_HitPosition = Definitions.To(new P(ray.Value, Stage.city.Ground(ray.Value))); return true; }
        internal void Frame() { UnityEngine.Time.frameCount++; InitializeRaycast(); OnUpdate(default); }
    }
}
namespace Colossal.UI.Binding { public sealed class ValueBinding<T> { public T value; public ValueBinding(string g, string n, T v) { value = v; } public void Update(T v) => value = v; } public sealed class TriggerBinding<A, B> { public Action<A, B> f; public TriggerBinding(string g, string n, Action<A, B> f) { this.f = f; } } }
namespace Game.UI { public abstract class UISystemBase : Unity.Entities.ComponentSystemBase { protected virtual void OnUpdate() { } protected void AddBinding(object o) { } internal void Frame() => OnUpdate(); } }
namespace Game.UI.Localization
{
    public interface ILocElement { } public struct LocalizedString : ILocElement { public string id; public LocalizedString(string id, string v, Dictionary<string, ILocElement> a) { this.id = id; } public static LocalizedString Id(string id) => new LocalizedString { id = id }; public static LocalizedString Value(string v) => new LocalizedString { id = v }; }
}
namespace Game.UI.Tooltip
{
    public enum TooltipColor { Info, Warning, Error } public class Tip { public string path; } public sealed class StringTooltip : Tip { public TooltipColor color; public string icon; public Game.UI.Localization.LocalizedString value; }
    public sealed class TooltipGroup : Tip { public enum Alignment { Start, End } public List<Tip> children = new List<Tip>(); public Alignment horizontalAlignment, verticalAlignment; public Unity.Mathematics.float2 position; }
    public sealed class TooltipUISystem { public TooltipGroup mouseGroup = new TooltipGroup(); }
    public abstract class TooltipSystemBase : Unity.Entities.ComponentSystemBase { protected virtual void OnUpdate() { } protected void AddMouseTooltip(Tip t) => World.GetOrCreateSystemManaged<TooltipUISystem>().mouseGroup.children.Add(t); protected void AddGroup(TooltipGroup g) { } internal void Frame() { World.GetOrCreateSystemManaged<TooltipUISystem>().mouseGroup.children.Clear(); OnUpdate(); } }
}
