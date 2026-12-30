using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Instachange;
using RampSolver;

/// <summary>What the test in the game does with road ends (src/Test/Bows.cs), with the real tool outside the game and the test's own hand. Arguments: words in the name of the case or "all", and how rough the land is in metres.</summary>
internal static class Bowed
{
    /// <summary>Player.Rest looks on for about so many seconds after nothing changes any more.</summary>
    private const double kCalm = 0.15;

    /// <summary>Why the land doesn't take that shape as the interchange lies now, with its bridges or with others: a limit that it would break. Null when it would fit.</summary>
    private static string Kept(Player p, Drawn plan)
    {
        string why = null; foreach (bool first in new[] { true, false })
        {
            var asked = Api.Solve(p.Choice.AskKept(p.tool.Target, plan, 4, first).ToString(), null, default); while (!asked.IsCompleted) p.Frame(); var o = Newtonsoft.Json.Linq.JObject.Parse(asked.Result); var got = o["plans"].FirstOrDefault();
            if (got != null && !(bool)got["steeper"]) return null; why = got != null ? "steeper than usual" : (string)o["refused"]?.FirstOrDefault()?["text"] ?? why;
        }
        return why;
    }

    public static int Run(string[] args)
    {
        string only = args.Length > 1 && args[1] != "all" ? args[1] : ""; double rough = args.Length > 2 ? double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 0; int wrong = 0, all = 0; bool say = Environment.GetEnvironmentVariable("SAY") != null;
        foreach (var c in Bows.All().Where(c => c.Key.Contains(only, StringComparison.Ordinal)))
        {
            Player p = null; Hand hand = null; bool grabbed = true; string said = null; double? wait = null; var clock = Stopwatch.StartNew(); double high = 0; var city = Play.Land(rough, 5);
            Func<Bows.Now> now = () => new Bows.Now(p.Choice) { state = new Edits.State { plan = p.tool.Plan, told = p.Choice.Told(), refused = p.tool.Refused?.said ?? p.tool.Refused?.title, good = p.Good, placed = p.tool.Placed, rests = !p.Searching, steps = p.Get<Steps>("m_Steps").Count }, handles = p.Points().Where(h => h.knob != RampSolver.Pull.kAside).ToList(), grabbed = grabbed, said = said, wait = wait, kept = rough > 0 ? plan => Kept(p, plan) : (Func<Drawn, string>)null };
            Action<string, bool?, string> tell = (what, ok, detail) => { all++; if (ok == false) wrong++; if (ok != true || say) Console.WriteLine($"{(ok == null ? "look " : ok.Value ? "      " : "WRONG")} {c.Key}: {what}{(string.IsNullOrEmpty(detail) ? "" : ": " + detail)}"); };
            Action<string> shown = type => { p = new Player(city); p.tool.Set("reset", 1); p.Pick(type); p.See(new V()); hand = new Hand { at = new P(new V(), city.Ground(new V())) }; p.tool.hand = hand; p.Rest(); };
            foreach (var a in c.Value(new Bows(now, tell)))
            {
                grabbed = true; said = null; wait = null; double from = 0;
                switch (a.kind)
                {
                    case "fresh": shown(a.name); p.tool.Set("placed", 1); p.Rest(); break;
                    case "aim": shown(a.name); break;
                    case "place": hand.Click(); p.Run(5); p.Rest(); break;
                    case "set": p.tool.Set(a.name, a.value); from = UnityEngine.Time.realtimeSinceStartup; p.Rest(); break;
                    case "turn": hand.turned = 0; hand.turning = true; p.Run(2); for (int i = 1; i <= 8; i++) { hand.turned = a.value * i / 8; p.Run(1); } hand.turning = false; p.Run(2); p.Rest(); break;
                    case "arrow":
                    {
                        var end = p.tool.Plan?.ends.FirstOrDefault(e => e.own == a.name) ?? default; if (end.own != null) p.See(end.at.Flat); p.Run(60); var arrow = p.Arrows().FirstOrDefault(x => x.AtEnd && x.up == a.value > 0 && !x.off); grabbed = arrow.ramp != null; if (!grabbed) break;
                        hand.at = hand.over = arrow.at; p.Run(3); var top = Arrows3D.Middle(arrow, UnityEngine.Camera.main); hand.over = new P(new V(top.x, top.z), top.y); p.Run(3); grabbed = p.tool.OverArrow(out _); if (grabbed) hand.Click(); p.Run(3); p.Rest(); break;
                    }
                    case "road": city.Highway(a.from, a.from + a.way * 300, height: city.Ground); break;
                    case "pull":
                        p.See(p.tool.Target.at); p.Run(12); hand.alone = a.alone; hand.at = hand.over = a.at; p.Run(3); hand.held = true; hand.Click(); p.Run(3); grabbed = p.Get<Drawn.Handle?>("m_Dragged") != null; V was = a.at.Flat;
                        if (grabbed) { foreach (V by in a.by) { V to = a.at.Flat + by; double t0 = UnityEngine.Time.realtimeSinceStartup, f = 0; while (f < 1) { f = Math.Min(1, (UnityEngine.Time.realtimeSinceStartup - t0) / a.seconds); hand.at = hand.over = new P(was + (to - was) * f, a.at.y); p.Run(1); } was = to; } p.Run(2); said = p.tool.AtLimit ?? p.tool.Unbent ?? p.tool.Joined; }
                        hand.held = false; from = UnityEngine.Time.realtimeSinceStartup; p.Run(1); p.Rest(); wait = Math.Max(0, UnityEngine.Time.realtimeSinceStartup - from - kCalm); hand.alone = false; break;
                }
                high = Math.Max(high, GC.GetTotalMemory(false) / 1e6); foreach (string t in p.Trouble()) tell(a.kind, false, t);
            }
            Console.WriteLine($"      {c.Key}: {clock.Elapsed.TotalSeconds:0} s, at most {high:0} MB");
        }
        Console.WriteLine($"{all} looked at, {wrong} wrong"); return wrong == 0 ? 0 : 1;
    }
}
