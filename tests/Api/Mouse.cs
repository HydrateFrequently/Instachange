using System;
using System.Collections.Generic;
using System.Linq;
using Instachange;
using RampSolver;

/// <summary>The pointer on a screen of 1920 by 1080 over a plan, sixty times a second, as InterchangeTool sees it: Stand, Light and Click with an eye of its own instead of the game's.</summary>
internal sealed class Mouse
{
    private double m_Away, m_Down, m_Turn; private readonly Choice m_Choice; private Drawn m_Plan; private float m_Now; private string m_Placed; private List<Drawn.Handle> m_Points;
    public readonly Steady steady = new Steady(); public readonly Apart apart = new Apart(); public bool follow, slides, busy, between, settled; public Func<List<Drawn.Arrow>, List<Drawn.Arrow>> stand; public float frame = 1 / 60f; public V look; private List<string> m_Keys = new List<string>(); public List<Apart.Thing> things = new List<Apart.Thing>(); public float Clock => m_Now; public string lit; public List<Pointed.Spot> spots; public List<Drawn.Arrow> arrows;
    private const double kWide = 540 / 0.5773502691896257; // the game looks through 60 degrees from top to bottom

    public Mouse(Drawn plan, Choice choice, double away, double down, double turn) { m_Choice = choice; m_Away = away; m_Down = down * Math.PI / 180; m_Turn = turn * Math.PI / 180; Show(plan); }

    public void Show(Drawn plan) { m_Plan = plan; spots = Pointed.Spots(plan); m_Points = plan.Points(); m_Keys = Apart.Keys(m_Points); m_Placed = null; Stand(); }
    public void Turn(double away, double down, double turn) { m_Away = away; m_Down = down * Math.PI / 180; m_Turn = turn * Math.PI / 180; }
    public void Fresh() { steady.Forget(); apart.Forget(); lit = null; over = null; m_Placed = null; Stand(); m_Now += 1; for (int i = 0; slides && settled && i < 3; i++) { Spread(); m_Now += 1; } }

    public void Stand()
    {
        int now = m_Choice.layers != 0 ? m_Choice.layers : m_Plan.layers; string key = now + " " + steady.Held; if (key == m_Placed) return; m_Placed = key;
        arrows = m_Plan.Arrows(now); arrows.AddRange(m_Plan.RampArrows(m_Choice.Lifted, arrows)); arrows = steady.Place(arrows, m_Plan, now); if (stand != null) arrows = stand(arrows);
    }

    // The eye looks at the middle of the interchange from m_Away metres.
    private double[] Right => new[] { Math.Cos(m_Turn), 0, -Math.Sin(m_Turn) };
    private double[] Up => new[] { Math.Sin(m_Turn) * Math.Sin(m_Down), Math.Cos(m_Down), Math.Cos(m_Turn) * Math.Sin(m_Down) };
    private double[] Ahead => new[] { Math.Sin(m_Turn) * Math.Cos(m_Down), -Math.Sin(m_Down), Math.Cos(m_Turn) * Math.Cos(m_Down) };
    private static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    public KeyValuePair<V, double> See(P p)
    {
        var at = new[] { p.x - look.x, p.y - m_Plan.aim.ground, p.z - look.z }; double z = Dot(at, Ahead) + m_Away; if (z <= 0) return new KeyValuePair<V, double>(new V(1e6, 1e6), 0);
        return new KeyValuePair<V, double>(new V(960 + Dot(at, Right) * kWide / z, 540 + Dot(at, Up) * kWide / z), kWide / z);
    }
    public bool Inside(V p) => p.x > 0 && p.x < 1920 && p.z > 0 && p.z < 1080;

    /// <summary>A place on an arrow as Arrows3D stands it up: from its sign, 0, to its tip, 1.</summary>
    private V On(Drawn.Arrow a, double part, double aside = 0)
    {
        var u = Up; double l = Math.Sqrt(u[0] * u[0] + (u[1] + 0.25) * (u[1] + 0.25) + u[2] * u[2]), size = Solid.Scale(Eye(a.at), a.ramp != null, a.room), low = Solid.Lowest(a.Level), up = (low + (Solid.kTop - low) * part) * size, side = ((a.up ? -Solid.kApart : Solid.kApart) + aside) * size;
        return See(new P(new V(a.at.x + Right[0] * side + u[0] / l * up, a.at.z + Right[2] * side + u[2] / l * up), a.at.y + 1.5 + (u[1] + 0.25) / l * up)).Key;
    }
    /// <summary>Metres from the eye.</summary>
    private double Eye(P p) { var to = Ahead; double x = p.x - look.x + to[0] * m_Away, y = p.y - m_Plan.aim.ground + to[1] * m_Away, z = p.z - look.z + to[2] * m_Away; return Math.Sqrt(x * x + y * y + z * z); }
    /// <summary>How far something stands aside from its true place now.</summary>
    private V Off(string key, P real) { V at = See(real).Key; return slides ? apart.At(key, at) - at : new V(); }
    public V Stands(Drawn.Handle h) => See(h.at).Key + Off(m_Keys[m_Points.FindIndex(x => x.at.Equals(h.at) && x.knob == h.knob && x.track == h.track && x.bend == h.bend)], h.at);
    public V Middle(Drawn.Arrow a) => On(a, 0.5) + Off(Apart.Key(a), a.at);
    private double Far(Drawn.Arrow a, V p) { V off = Off(Apart.Key(a), a.at); return Enumerable.Range(0, 7).Min(i => (On(a, i / 6.0) + off - p).Length); }
    private double[] Whole(Drawn.Arrow a) { a.to = a.ramp == null ? a.to : 0; double low = Solid.Lowest(a.Level) / (Solid.kTop - Solid.Lowest(a.Level)); var all = new[] { On(a, -low, -Solid.kWide / 2), On(a, -low, Solid.kWide / 2), On(a, 1, -Solid.kWide / 2), On(a, 1, Solid.kWide / 2) }; return new[] { all.Min(x => x.x), all.Max(x => x.x), all.Min(x => x.z), all.Max(x => x.z) }; }
    /// <summary>What InterchangeTool.Spread does.</summary>
    private void Spread()
    {
        if (!slides) return; things = Apart.Of(m_Plan, spots, m_Points, m_Keys, arrows, See, Whole); double k = kWide / m_Away; var a = Ahead; var u = Up;
        apart.Step(m_Now, new[] { a[0] * kWide, a[1] * kWide, a[2] * kWide, u[0] * kWide, u[1] * kWide, u[2] * kWide, (look.x - a[0] * m_Away) * k, -a[1] * m_Away * k, (look.z - a[2] * m_Away) * k, kWide }, things, follow, busy, Apart.Covered(1920, false), 1920);
    }

    private readonly Dictionary<string, double> m_Far = new Dictionary<string, double>();
    public string Road(V p) => Pointed.Under(spots, See, p, m_Far)?.thing;
    /// <summary>All points, where they stand on the screen.</summary>
    public List<Pointed.Mark> marks = new List<Pointed.Mark>();

    /// <summary>Whether a point belongs to this road or ramp. Road ends belong to all.</summary>
    public static bool Belongs(Drawn.Handle h, string lit) => h.knob == Settings.kStub || lit != null && (Pointed.Thing(h.track) == lit || h.knob == Drawn.kJunction && (lit == "road" || (lit.StartsWith("off", StringComparison.Ordinal) || lit.StartsWith("on", StringComparison.Ordinal)) && lit.EndsWith(h.track.Substring(h.track.Length - 3), StringComparison.Ordinal)));

    /// <summary>The arrow that a click takes now, a grey one too, or null.</summary>
    public Drawn.Arrow? over;
    /// <summary>The point that a click takes now, or null.</summary>
    public Drawn.Handle? under;

    /// <summary>The next moment, with the pointer here.</summary>
    public void To(V p)
    {
        m_Now += frame; Stand(); Spread(); over = null; double best = 1e9, edge = 1e9; var edges = new List<double>(); foreach (var a in arrows) { double d = Far(a, p); edges.Add(Math.Max(0, d - (On(a, 0, Solid.kWide / 2) - On(a, 0)).Length)); if (d < best) { best = d; edge = Math.Max(0, d - (On(a, 0, Solid.kWide / 2) - On(a, 0)).Length); over = a; } }
        steady.Hold(over, best); string on = Road(p); bool arrow = best < Steady.kNear;
        marks = m_Points.Select(h => new { h, at = new KeyValuePair<V, double>(Stands(h), See(h.at).Value) }).Where(x => x.at.Value > 0).Select(x => new Pointed.Mark { point = x.h, at = x.at.Key, half = Pointed.kPoint * x.at.Value, high = Pointed.kPoint * x.at.Value * Math.Sin(m_Down) }).ToList();
        between = Pointed.Between(edges.Concat(marks.Select(x => x.Edge(p)))); if (between) { over = null; under = null; lit = on; return; }
        if (!arrow || marks.Any(x => x.Under(p) || (x.at - p).Length < edge)) over = null; if (over != null) on = null; lit = on;
        under = over != null ? null : Pointed.Take(marks, p, on != null && m_Plan.can.Contains(on) ? on : null); if (under?.track != null) lit = Pointed.Thing(under.Value.track);
    }

    /// <summary>What an arrow covers on the screen: from left to right, and from its foot to its top.</summary>
    public double[] Box(Drawn.Arrow a) { var all = new[] { On(a, 0, -Solid.kWide / 2), On(a, 0, Solid.kWide / 2), On(a, 1, -Solid.kWide / 2), On(a, 1, Solid.kWide / 2) }; return new[] { all.Min(x => x.x), all.Max(x => x.x), all.Min(x => x.z), all.Max(x => x.z) }; }
    public List<Drawn.Handle> Points => m_Points;
}
