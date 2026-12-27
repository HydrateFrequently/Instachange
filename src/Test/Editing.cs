using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RampSolver;
using UnityEngine;
using Script_ = System.Func<System.Collections.IEnumerator>;

namespace Instachange
{
    // Chains of changes to one interchange, where nothing is set back between them: see Edits.
    public partial class TestSystem
    {
        private const int kChain = 14, kLong = 50;

        /// <summary>Each case has a chain of its own; its number is in the results, for tests/stage.sh chains. The types are those that were played most, and one of each other sort.</summary>
        private IEnumerable<KeyValuePair<string, Script_>> Editing()
        {
            string[] flat = { "Turbine", "Stack", "Cloverleaf", "Diamond", "Single point (SPUI)", "Trumpet", "Three flyovers and a loop", "Dogbone", "Evenly split Y" }, uneven = { "Turbine", "Stack", "Cloverleaf", "Diamond", "Trumpet", "Partial cloverleaf A" }; Func<string, bool> there = n => Catalog.Tiles.Any(t => t.type == n);
            int number = 0; Func<string, int, Func<int, Script_>, KeyValuePair<string, Script_>> one = (name, i, script) => C(name, script(i)); // an iterator may not keep its counter in a script
            foreach (string n in flat.Where(there)) yield return one(n + ", edited", ++number, i => () => Chain(n, i, kChain, false, true));
            foreach (string n in uneven.Where(there)) yield return one(n + ", edited on uneven land", ++number, i => () => Chain(n, i, kChain, true, false));
            foreach (string n in new[] { "Turbine", "Cloverstack" }.Where(there)) yield return one(n + ", a long session", ++number, i => () => Chain(n, i, kLong, false, false));
            foreach (string n in new[] { "Turbine", "Stack", "Cloverleaf", "Dogbone" }.Where(there)) yield return C(n + ", squares while it follows the pointer", () => Following(n));
        }

        private Edits.State Stands() => new Edits.State { plan = m_Tool.Plan, told = m_Tool.choice.Told(), refused = m_Tool.Refused?.said ?? m_Tool.Refused?.title, good = m_Tool.Buildable && m_Tool.Plan?.Broken == false, placed = m_Tool.Opened, rests = m_Tool.Rests, steps = m_Tool.Backs };

        /// <summary>So many changes one after the other, also after one that does not fit. Then either it is built as it is, or all is taken back and has to be as at the beginning.</summary>
        private IEnumerator Chain(string type, int number, int count, bool hill, bool build)
        {
            yield return Find(hill); yield return Empty(); yield return Pick(type); yield return Aim(hill ? m_Hill : m_Field); if (m_Tool.Plan == null) { m_To.Add("it can be placed", hill ? Results.kLook : Results.kFail, Why(Told())); yield break; }
            m_Tool.Set("placed", 1); m_Tool.Set("advanced", 1); yield return Frames(3); yield return Rest(); m_Angle = 75; Frame(m_Tool.Plan, 75); yield return Wait(1); var edits = new Edits(number); var first = Stands(); var now = first; int did = 0, missed = 0;
            for (int i = 1; i <= count; i++)
            {
                var e = edits.Next(now, m_Tool.Handles, m_Tool.Arrows, m_Tool.choice, m_Tool.Target); if (e == null) continue; m_Grabbed = true; m_Tool.Waited = null; Clock = true;
                if (e.Pulls) yield return Quick(e.handle.at, e.by, (float)e.seconds, e.alone); else if (e.kind == "arrow") yield return Press(e.arrow); else yield return SetTo(e.name, e.value);
                if (!m_Grabbed) { Clock = false; missed++; continue; } yield return Until(() => m_Tool.Waited != null || m_Tool.Rests && m_Tool.Plan == now.plan, 12); Clock = false; double? wait = m_Tool.Waited == null ? (double?)null : m_Tool.WaitedFor; int shapes = m_Tool.WaitedShapes; yield return Rest(20);
                var next = Stands(); string bad = edits.After(e, now, next, m_Tool.choice, wait, wait == null ? 1 : shapes); did++; m_To.Is(FormattableString.Invariant($"change {i}, {e.kind}"), bad == null, bad == null ? $"{e.text}{(next.good ? "" : ", does not fit")}" : $"{bad}. After: {edits.Did}", bad == null ? null : Told()); if (bad != null) yield return Shot($"change {i}", m_Tool.Plan, 75);
                now = next; if (!now.placed) yield break;
            }
            m_To.Add("the chain", did >= count / 2 ? Results.kPass : Results.kLook, $"number {number}: {did} changes, {edits.Red} did not fit, {missed} not found by the pointer; {edits.Pulls}"); string slow = edits.Slower(); m_To.Is("pulls do not get slower with time", slow == null, slow); yield return Shot("after the chain", m_Tool.Plan, 75);
            if (build)
            {
                for (int i = 0; i < 20 && !Stands().good && m_Tool.Undoes == "step"; i++) { m_Tool.Set("undo", 1); yield return Frames(3); yield return Rest(20); }
                if (m_To.Is("it fits, if need be after Undo", Stands().good, Why(Told()))) yield return Build(false); yield return Empty(); yield break;
            }
            for (int i = 0; i < 100 && m_Tool.Undoes == "step"; i++) { m_Tool.Set("undo", 1); yield return Frames(3); } yield return Rest(20); var back = Edits.Back(first, Stands()); m_To.Is("all taken back it is as at the beginning", back.Count == 0, string.Join("; ", back)); m_Tool.Set("placed", 0); yield return Empty();
        }

        /// <summary>A square clicked before the interchange is placed: its shape stays while it goes over uneven land. The land may move the ramps by so many metres on average.</summary>
        private IEnumerator Following(string type)
        {
            const double kMoved = 20; yield return Find(false); yield return Find(true); yield return Empty(); var all = Preset.Of(type);
            for (int n = 1; n < all.Count && n <= 3; n++)
            {
                var p = all[n]; if (p.type != type) continue; yield return Pick(type); yield return Aim(m_Field); if (!p.Fits(m_Tool.choice, m_Tool.Target)) continue; yield return SetTo("preset", n); yield return Rest(20); var icon = m_Tool.Plan; if (icon == null) { m_To.Is(p.name + ": there is a shape on flat land", false, Why(Told())); continue; }
                foreach (var by in new[] { new V(0, 0), new V(120, 60), new V(-90, 130) })
                {
                    yield return Aim(m_Hill + by); string what = FormattableString.Invariant($"{p.name}, {by.x:0}, {by.z:0} m on the hill"); if (m_Tool.Plan == null) { m_To.Add(what, Results.kLook, Why(Told())); continue; }
                    double off = Edits.Off(icon, m_Tool.Plan); m_To.Is(what + ": it keeps its shape", off < kMoved && m_Tool.choice.Is(p), FormattableString.Invariant($"{off:0} m off{(m_Tool.choice.Is(p) ? "" : ", and its square is not lit")}"));
                }
                yield return Shot(p.name + " on the hill", m_Tool.Plan, 35);
            }
            yield return Empty();
        }
    }
}
