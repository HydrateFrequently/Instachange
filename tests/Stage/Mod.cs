// The parts of the mod that only talk to the game, for the stage: the city is the made-up one.
using System;
using System.Collections.Generic;
using System.Linq;
using Game.Prefabs;
using RampSolver;
using Unity.Entities;
using Unity.Mathematics;

namespace Instachange
{
    internal static class Stage
    {
        public static FakeCity city = new FakeCity(); public static readonly List<string> log = new List<string>(); public static bool tight;
        /// <summary>What the game was asked to show last, and what it built.</summary>
        public static Drawn asked;
    }
    internal sealed class MainThreadSystem { public static MainThreadSystem Instance = new MainThreadSystem(); public static int Number => Stage.city.number; public static bool InCity = true; }
    internal sealed class City : ICity
    {
        public City(MainThreadSystem s) { } private static FakeCity C => Stage.city;
        public int Number => C.Number; public bool Left => C.Left; public bool Alive(Id id) => C.Alive(id); public Segment Segment(Id id) => C.Segment(id); public Node Node(Id id) => C.Node(id); public List<Segment> Near(V a, V b) => C.Near(a, b); public List<Curved> Wires(V a, V b) => C.Wires(a, b); public double Ground(V p) => C.Ground(p); public double? Water(V p) => C.Water(p);
        public IReadOnlyList<RoadType> Roads => C.Roads; public RoadType Named(string n, out bool locked) => C.Named(n, out locked); public TurnFlags Turns => C.Turns;
    }
    internal static class Mod
    {
        public sealed class Log { public void Info(string m) { lock (Stage.log) Stage.log.Add("info " + m); } public void Warn(string m) { lock (Stage.log) Stage.log.Add("WARN " + m); } public void Error(Exception e, string m) { lock (Stage.log) Stage.log.Add("ERROR " + m + ": " + e); } } public static readonly Log log = new Log();
    }
    /// <summary>What the recorder of a test build (src/Test/Waiting.cs) asks for.</summary>
    internal static class TestSystem { public static bool Running, Clock; }
    internal static class TuneSystem { public static string Values => ""; }
    internal static class OptionsPage { public static bool Lines, Listening, FreezePressed; public static bool Tight => Stage.tight; public static string FreezeKey => "H"; }
    internal static class Definitions
    {
        public static float3 To(P p) => new float3((float)p.x, (float)p.y, (float)p.z); public static Colossal.Mathematics.Bezier4x3 To(P[] c, Func<P, P> m) => new Colossal.Mathematics.Bezier4x3 { a = To(m(c[0])), b = To(m(c[1])), c = To(m(c[2])), d = To(m(c[3])) };
        public static void Write(EntityManager em, EntityCommandBuffer cb, City city, Drawn plan, uint seed, Func<P, P> move, Rules rules = null) { foreach (var r in plan.roads) if (city.Named(r.prefab, out _) == null) throw new Refusal("place", "The road type " + r.prefab + " is gone."); Stage.asked = plan; }
    }
    /// <summary>The game's marks, as the stage is told to show them.</summary>
    public partial class InterchangeTool { internal static string[] marks = new string[0]; private string Signs() => "";
#if !BEFORE_KINDS // tests/replay.sh builds older versions too
        partial void Kinds(ref List<string> kinds) => kinds = marks.ToList();
#endif
    }
    internal sealed class LandViewSystem { public bool Shows => false; }
    internal static class Digging { public sealed class Place { } public static void Dig(World w, Ditch d, double sides, List<Place> land) { } }
    internal sealed class RulesSystem { public void Add(Drawn p, Rules r, bool a, bool b) { } }
    internal sealed class UndoSystem
    {
        internal sealed class Old { } internal sealed class Entry { public Drawn plan; public int zoned; public List<Digging.Place> land; }
        public readonly List<Entry> all = new List<Entry>(); public Entry Last => all.LastOrDefault(); public Entry Note(Drawn p, City c, int zoned) { var e = new Entry { plan = p, zoned = zoned }; all.Add(e); return e; } public void Forget(Entry e) => all.Remove(e);
        public List<Old> Lay(Entry e, EntityCommandBuffer cb, City c) => new List<Old>(); public Action<Entry> back = e => { }; public readonly List<string> lands = new List<string>(); public bool raised; public bool Land(Entry e, bool again) { if (!raised) return false; lands.Add(again ? "again" : "before"); return true; } public void Taken(Entry e, List<Old> l) { all.Remove(e); back(e); }
    }
    internal sealed class CleanTool { public bool Active => false; public bool OnPanel => false; public string State() => "{}"; public void Set(string n, double v) { } public string Says(out int n) { n = 0; return ""; } }
}
namespace Colossal.PSI.Environment
{
    /// <summary>Where the recorder writes: a folder of this run.</summary>
    public static class EnvPath { public static readonly string kUserDataPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "instachange-stage-" + System.Environment.ProcessId); }
}
