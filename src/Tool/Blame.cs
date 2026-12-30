using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// For a number that doesn't fit: which other numbers are in the way, and the nearest one that fits (owner, 28 December 2026: "Number(s) that need to change in order to allow for the red number to be viable gets a
    /// small yellow outline"). It asks the solver the same question again, each time with one of the other numbers let go, and the answers come one after the other. Beside the game, and knows nothing of it.
    /// </summary>
    internal sealed class Blame
    {
        /// <summary>A number that the player has set, and the question without it.</summary>
        public sealed class Way { public string name; public JObject question; }
        /// <summary>A value between the last one that fitted and the one that doesn't, and its question.</summary>
        public sealed class Step { public double value; public JObject question; }

        private readonly object m_Lock = new object();
        private CancellationTokenSource m_Now;
        private readonly List<string> m_Ways = new List<string>();
        private readonly Dictionary<string, List<P[]>> m_Roads = new Dictionary<string, List<P[]>>();
        private double? m_Nearest;
        private bool m_Loose;

        public bool Busy { get { lock (m_Lock) return m_Now != null; } }
        /// <summary>The numbers of which each, changed alone, makes room. Those that are known so far.</summary>
        public IReadOnlyList<string> Ways { get { lock (m_Lock) return m_Ways.ToList(); } }
        /// <summary>The value nearest to the asked one that fits, or null.</summary>
        public double? Nearest { get { lock (m_Lock) return m_Nearest; } }
        /// <summary>The number fits after all, once everything that the player has not set may go anywhere. Then nothing is in its way.</summary>
        public bool Loose { get { lock (m_Lock) return m_Loose; } }
        /// <summary>The stretches on the map that a number is about, or null while they are not known.</summary>
        public List<P[]> Roads(string name) { lock (m_Lock) return m_Roads.TryGetValue(name, out var r) ? r : null; }

        /// <summary>What is looked for makes way for a question of the player's. What is known stays.</summary>
        public void Stop() { lock (m_Lock) { m_Now?.Cancel(); m_Now = null; } }
        public void Forget() { lock (m_Lock) { Stop(); m_Ways.Clear(); m_Roads.Clear(); m_Nearest = null; m_Loose = false; } }

        /// <summary>Without a search: this one is in the way.</summary>
        public void Is(string way) { lock (m_Lock) { Forget(); m_Ways.Add(way); } }

        /// <summary>asked: the number itself. steps: the first lies next to the value that fitted, the last next to the one that doesn't. known: the nearest value, if it is known already. roads: looks up the stretches of a number.</summary>
        public void Start(string name, JObject asked, IReadOnlyList<Way> ways, IReadOnlyList<Step> steps, double? known, Func<string, CancellationToken, Task<List<P[]>>> roads)
        {
            Forget(); var stop = new CancellationTokenSource(); lock (m_Lock) { m_Now = stop; m_Nearest = known; } Run(name, asked, ways, steps, roads, stop);
        }

        private async void Run(string name, JObject asked, IReadOnlyList<Way> ways, IReadOnlyList<Step> steps, Func<string, CancellationToken, Task<List<P[]>>> roads, CancellationTokenSource own)
        {
            var stop = own.Token; Func<Action, bool> note = a => { lock (m_Lock) { if (stop.IsCancellationRequested) return false; a(); return true; } };
            Func<string, Task> show = async n => { var l = await roads(n, stop).ConfigureAwait(false); note(() => m_Roads[n] = l); };
            try
            {
                if (await Fits(asked, stop).ConfigureAwait(false)) { note(() => m_Loose = true); return; }
                if (name != null) await show(name).ConfigureAwait(false);
                foreach (var w in ways) if (await Fits(w.question, stop).ConfigureAwait(false)) { if (!note(() => m_Ways.Add(w.name))) return; await show(w.name).ConfigureAwait(false); }
                // Half of the way each time.
                int fits = -1, not = steps.Count; while (not - fits > 1) { int i = (fits + not) / 2; if (await Fits(steps[i].question, stop).ConfigureAwait(false)) { fits = i; if (!note(() => m_Nearest = steps[i].value)) return; } else not = i; if (stop.IsCancellationRequested) return; }
            }
            catch (OperationCanceledException) { }
            catch (Refusal) { } // the city went away
            catch (Exception e) { Solving.warn("tool, what is in the way: " + e); }
            finally { lock (m_Lock) if (m_Now == own) m_Now = null; }
        }

        private static async Task<bool> Fits(JObject question, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested(); var text = await (Calm.s_Solver ?? Api.Solve)(question.ToString(Formatting.None), null, stop).ConfigureAwait(false); stop.ThrowIfCancellationRequested(); return ((JArray)JObject.Parse(text)["plans"]).HasValues;
        }

        /// <summary>The stretches of a number: those that a little more or less of it changes, or else those that it is about. question: with every size as the plan has it. row: with the value of the plan as the usual one.</summary>
        public static async Task<List<P[]>> Look(JObject question, Drawn plan, Row row, CancellationToken stop)
        {
            if (row.name == "clearance") { var over = Touched.Crossings(plan.roads, row.usual); if (over.Count > 0) return over; }
            var l = Touched.Only(row.name) || plan.Broken ? new List<IReadOnlyList<Drawn.Road>>() : (await Solving.Beside(question.ToString(Formatting.None), row, stop).ConfigureAwait(false)).Select(p => Drawn.Of(p, plan.aim, plan.rotation).roads).ToList<IReadOnlyList<Drawn.Road>>();
            var r = l.Count == 0 ? new List<P[]>() : Touched.By(plan.roads, l[0], l.Skip(1).ToList()); return r.Count > 0 ? r : Touched.About(row.name, plan.roads, plan.aim.ground);
        }
    }
}
