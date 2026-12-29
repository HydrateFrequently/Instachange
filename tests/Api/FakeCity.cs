using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Instachange;
using RampSolver;

/// <summary>A city made of numbers, with the road types that the tests need.</summary>
internal sealed class FakeCity : ICity, IGame
{
    private readonly Dictionary<Id, Segment> m_Roads = new Dictionary<Id, Segment>();
    private readonly Dictionary<Id, Node> m_Nodes = new Dictionary<Id, Node>();
    private readonly List<RoadType> m_Types = new List<RoadType>();
    public readonly HashSet<string> locked = new HashSet<string>();
    public Func<V, double> ground = v => 500;
    public Func<V, double?> water = v => null;
    public bool left, loaded = true;
    public int number = 1, reads;
    private int m_Next = 1000;

    public FakeCity()
    {
        for (int n = 1; n <= 5; n++) Add(new RoadType { name = $"Highway Oneway - {n} lane{(n > 1 ? "s" : "")}", road = true, highway = true, oneway = true, lanes = n, width = 4 * n + 4, cost = 100 * n, bridge = 80, sides = 0xffffffff });
        foreach (int n in new[] { 2, 3, 4 }) Add(new RoadType { name = $"Highway Twoway - {n} lanes", road = true, highway = true, lanes = n, width = 4 * n + 4, cost = 90 * n, bridge = 80, sides = 0xffffffff });
        Add(new RoadType { name = "Medium Road", road = true, lanes = 4, width = 24, cost = 50, bridge = 80, sides = 0xffffffff });
        Add(new RoadType { name = "Medium Road Oneway", road = true, oneway = true, lanes = 2, width = 16, cost = 40, bridge = 80, sides = 0xffffffff });
        Add(new RoadType { name = "Small Road", road = true, lanes = 2, width = 16, cost = 30, bridge = 80, sides = 0xffffffff });
        Add(new RoadType { name = "Large Road", road = true, lanes = 6, width = 32, cost = 70, bridge = 80, sides = 0xffffffff });
        Add(new RoadType { name = "XL Road Divided", road = true, lanes = 8, width = 40, cost = 90, bridge = 80, sides = 0xffffffff });
        Add(new RoadType { name = "Train Track", lanes = 0, width = 8 }); Add(new RoadType { name = "Double Train Track", lanes = 0, width = 14 });
    }

    private void Add(RoadType t) => m_Types.Add(t);
    public RoadType Type(string name) => m_Types.First(t => t.name == name);
    private Id New() => new Id(m_Next++, 1);

    public Id AddNode(P at) { var n = new Node { id = New(), at = new P(new V((float)at.x, (float)at.z), (float)at.y) }; m_Nodes[n.id] = n; return n.id; }

    /// <summary>A road through places, a node at each, straight between them.</summary>
    public List<Id> Road(string type, params P[] places) => Road(type, places.Select(AddNode).ToArray());

    public List<Id> Road(string type, Id[] nodes)
    {
        var r = new List<Id>();
        for (int i = 0; i + 1 < nodes.Length; i++)
        {
            P a = m_Nodes[nodes[i]].at, d = m_Nodes[nodes[i + 1]].at; Func<double, P> on = f => new P(a.Flat * (1 - f) + d.Flat * f, a.y * (1 - f) + d.y * f);
            var s = new Segment { id = New(), start = nodes[i], end = nodes[i + 1], type = Type(type), curve = new Curved(a, on(1 / 3.0), on(2 / 3.0), d), width = Type(type).width, track = type.Contains("Track") };
            // With three lanes two run along it and one back, as the game says it. For an even number the city may say nothing.
            s.Lanes(s.type.lanes == 3 ? new[] { -4, 0, 4 }.Select(x => new KeyValuePair<double, bool>(left ? -x : x, x < 0)).ToArray() : new KeyValuePair<double, bool>[0], left);
            m_Roads[s.id] = s; m_Nodes[s.start].ends.Add(s.id); m_Nodes[s.end].ends.Add(s.id); r.Add(s.id);
        }
        return r;
    }

    /// <summary>One road along a curve, with nodes of its own.</summary>
    public Id Lay(string type, P[] c)
    {
        var s = new Segment { id = New(), start = AddNode(c[0]), end = AddNode(c[3]), type = Type(type), curve = new Curved(c[0], c[1], c[2], c[3]), width = Type(type).width, track = type.Contains("Track") };
        s.Lanes(new KeyValuePair<double, bool>[0], left); m_Roads[s.id] = s; m_Nodes[s.start].ends.Add(s.id); m_Nodes[s.end].ends.Add(s.id); return s.id;
    }

    /// <summary>Everything of a plan as roads that are there, in the order of the plan.</summary>
    public List<Id> Put(Drawn plan, V by = default)
    {
        var r = new List<Id>(); Func<P, P> to = p => new P(p.Flat + by, p.y); var nodes = plan.nodes.Select(n => AddNode(to(n.at))).ToArray();
        foreach (var x in plan.roads)
        {
            var s = new Segment { id = New(), start = nodes[x.from], end = nodes[x.to], type = Type(x.prefab), curve = new Curved(to(x.curve[0]), to(x.curve[1]), to(x.curve[2]), to(x.curve[3])), width = Type(x.prefab).width };
            s.Lanes(new KeyValuePair<double, bool>[0], left); m_Roads[s.id] = s; m_Nodes[s.start].ends.Add(s.id); m_Nodes[s.end].ends.Add(s.id); r.Add(s.id);
        }
        return r;
    }

    /// <summary>Builds a plan as the game does: what it replaces goes, and it joins the nodes that are there. Gives back what takes it all away again.</summary>
    public Action Build(Drawn plan)
    {
        var gone = plan.remove.Distinct().Select(id => m_Roads[id]).ToList(); foreach (var s in gone) Remove(s.id); var nodes = plan.nodes.Select(n => n.joins ?? AddNode(n.at)).ToArray(); var made = new List<Id>();
        foreach (var x in plan.roads)
        {
            var s = new Segment { id = New(), start = nodes[x.from], end = nodes[x.to], type = Type(x.prefab), curve = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]), width = Type(x.prefab).width };
            s.Lanes(new KeyValuePair<double, bool>[0], left); Add(s); made.Add(s.id);
        }
        return () => { foreach (var id in made) Remove(id); foreach (var s in gone) Add(s); };
    }
    private void Add(Segment s) { m_Roads[s.id] = s; m_Nodes[s.start].ends.Add(s.id); m_Nodes[s.end].ends.Add(s.id); }

    /// <summary>Both carriageways of a straight highway from one place to another, with a node every so many metres. The first list runs that way.</summary>
    public List<Id>[] Highway(V from, V to, double gap = 24, double every = 100, string type = "Highway Oneway - 3 lanes", Func<V, double> height = null)
    {
        height = height ?? ground; var d = to - from; double h = Math.Atan2(d.z, d.x); int n = (int)Math.Round(d.Length / every); var aside = V.Right(h) * (gap / 2 * (left ? -1 : 1));
        Func<int, V, P> at = (i, side) => { var v = from + d * (i / (double)n) + side; return new P(v, height(v)); };
        return new[] { Road(type, Enumerable.Range(0, n + 1).Select(i => at(i, aside)).ToArray()), Road(type, Enumerable.Range(0, n + 1).Select(i => at(n - i, aside * -1)).ToArray()) };
    }

    public void Remove(Id road) { var s = m_Roads[road]; m_Roads.Remove(road); m_Nodes[s.start].ends.Remove(road); m_Nodes[s.end].ends.Remove(road); }

    // ---- ICity ----
    public int Number => number;
    public bool Left => left;
    public bool Alive(Id id) => m_Roads.ContainsKey(id) || m_Nodes.ContainsKey(id);
    public Segment Segment(Id id) => m_Roads.TryGetValue(id, out var s) ? s : null;
    public Node Node(Id id) => m_Nodes[id];
    public List<Segment> Near(V from, V to) => m_Roads.Values.Where(s =>
    {
        var p = new[] { s.curve.a, s.curve.b, s.curve.c, s.curve.d };
        return p.Max(x => x.x) + s.width / 2 >= from.x && p.Min(x => x.x) - s.width / 2 <= to.x && p.Max(x => x.z) + s.width / 2 >= from.z && p.Min(x => x.z) - s.width / 2 <= to.z;
    }).ToList();
    private readonly List<Curved> m_Wires = new List<Curved>();
    public void Wire(P[] c) => m_Wires.Add(new Curved(c[0], c[1], c[2], c[3]));
    public bool Has(string type) => m_Types.Any(t => t.name == type);
    /// <summary>A power line with a pylon at each of these places.</summary>
    public void Line(params P[] pylons) { for (int i = 0; i + 1 < pylons.Length; i++) { P a = pylons[i], d = pylons[i + 1]; Func<double, P> on = f => new P(a.Flat * (1 - f) + d.Flat * f, a.y * (1 - f) + d.y * f); m_Wires.Add(new Curved(a, on(1 / 3.0), on(2 / 3.0), d)); } }
    public List<Curved> Wires(V from, V to) => m_Wires.Where(c => Math.Max(c.a.x, c.d.x) >= from.x && Math.Min(c.a.x, c.d.x) <= to.x && Math.Max(c.a.z, c.d.z) >= from.z && Math.Min(c.a.z, c.d.z) <= to.z).ToList();
    public double Ground(V p) => ground(p);
    public double? Water(V p) => water(p);
    public IReadOnlyList<RoadType> Roads => m_Types.Where(t => t.road && !locked.Contains(t.name)).ToList();
    public RoadType Named(string name, out bool isLocked) { isLocked = locked.Contains(name); return m_Types.FirstOrDefault(t => t.road && t.name == name); }
    public TurnFlags Turns => new TurnFlags { left = 1, right = 2, straight = 4 };

    // ---- IGame ----
    public Task<T> Read<T>(Func<ICity, T> f) => Task.Run(() => { lock (this) { reads++; if (!loaded) throw new Refusal("no_city", "No city is loaded."); return f(this); } });
}
