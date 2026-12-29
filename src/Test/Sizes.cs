using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RampSolver;
using Script_ = System.Func<System.Collections.IEnumerator>;

namespace Instachange
{
    // An interchange begins small, keeps its size and its legs while it follows the pointer, and a locked size holds (owner, 29 December 2026: "we need it to calm the heck down").
    public partial class TestSystem
    {
        private IEnumerable<KeyValuePair<string, Script_>> Steadily()
        {
            Func<string, bool> there = n => Catalog.Tiles.Any(t => t.type == n);
            foreach (string t in new[] { "Cloverleaf", "Turbine" }.Where(there)) yield return C(t + ", size and legs stay on flat land", () => Calmly(t, false));
            foreach (string t in new[] { "Cloverleaf", "Three flyovers and a loop" }.Where(there)) yield return C(t + ", size and legs stay along a highway", () => Calmly(t, true));
            foreach (string t in new[] { "Stack", "Trumpet" }.Where(there)) yield return C(t + ", a locked size holds on the hill", () => Locked(t));
            foreach (string t in new[] { "Cloverleaf", "Turbine" }.Where(there)) yield return C(t + ", grows a little for a far pull", () => Grows(t));
        }

        private static Dictionary<string, double> Legs(Drawn plan) => plan.ends.Where(e => e.leg != null).GroupBy(e => e.leg).ToDictionary(g => g.Key, g => (g.First().at.Flat - plan.aim.at).Length);

        /// <summary>Over flat land, or along a highway from side to side of its middle.</summary>
        private IEnumerator Calmly(string type, bool highway)
        {
            yield return Find(false); yield return Empty(); if (highway) { yield return Put(New().Way(Lay.kHighway, m_Field, 0, -Out, Out).roads); if (!m_Layer.Built) { m_To.Add("the test's own roads stand", Results.kLook, "the game refused them, so this case says nothing about the mod"); yield return Empty(); yield break; } }
            yield return Pick(type); double size = 0; Dictionary<string, double> legs = null;
            for (int i = 0; i < 6; i++)
            {
                yield return Aim(m_Field + (highway ? new V(i % 2 == 0 ? -4 : 4, -50 + 20 * i) : new V(-40 + 16 * i, 30 - 12 * i))); string what = $"place {i + 1}"; if (!m_To.Is(what + ": it fits", Stands().good, Why(Told()))) { yield return Shot(what, m_Tool.Plan, 75); continue; }
                var plan = m_Tool.Plan; var now = Legs(plan); if (legs == null) { size = plan.across; legs = now; continue; }
                m_To.Is(what + ": the size stays", Math.Abs(plan.across - size) < 1, FormattableString.Invariant($"{size:0} m, now {plan.across:0} m"));
                double most = now.Where(e => legs.ContainsKey(e.Key)).Select(e => Math.Abs(e.Value - legs[e.Key])).DefaultIfEmpty(0).Max(); m_To.Is(what + ": the legs stay", most < 20, FormattableString.Invariant($"{most:0} m at most"));
            }
            yield return Shot("at the last place", m_Tool.Plan, 75); yield return Empty();
        }

        /// <summary>With the lock closed it may get red on uneven land, and no other size.</summary>
        private IEnumerator Locked(string type)
        {
            yield return Find(false); yield return Find(true); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); if (!m_To.Is("it fits on flat land", Stands().good, Why(Told()))) yield break; double size = m_Tool.Plan.across; yield return SetTo("size", Math.Round(size)); yield return Rest(20);
            foreach (var by in new[] { new V(0, 0), new V(120, 60), new V(-90, 130) })
            {
                yield return Aim(m_Hill + by); string what = FormattableString.Invariant($"{by.x:0}, {by.z:0} m on the hill"); if (m_Tool.Plan == null) { m_To.Add(what, Results.kLook, Why(Told())); continue; }
                m_To.Is(what + ": the same size", Math.Abs(m_Tool.Plan.across - size) < 1, FormattableString.Invariant($"{size:0} m, now {m_Tool.Plan.across:0} m, {(Stands().good ? "it fits" : "red")}"));
            }
            yield return Shot("on the hill", m_Tool.Plan, 35); yield return SetTo("size", 0); yield return Empty();
        }

        /// <summary>The smallest has no spare room, so it gets a little larger where a road end is pulled far aside.</summary>
        private IEnumerator Grows(string type)
        {
            yield return Find(false); yield return Empty(); yield return Pick(type); yield return Aim(m_Field); m_Tool.Set("placed", 1); yield return Frames(3); yield return Rest(); if (!m_To.Is("it fits", Stands().good, Why(Told()))) yield break; m_Angle = 75; Frame(m_Tool.Plan, 75); yield return Wait(0.7f);
            var was = m_Tool.Plan; var end = m_Tool.Handles.FirstOrDefault(h => h.knob == Settings.kStub && h.Swings); if (!m_To.Is("there is a road end to pull", end.knob != null)) yield break; V way = Outward(was, end), by = new V(way.z, -way.x) * ((end.at.Flat - was.aim.at).Length * 0.3); V to = end.at.Flat + by;
            yield return Quick(end.at, by, 0.8f); yield return Rest(20); if (!m_To.Is("it still fits", m_Grabbed && Stands().good, Why(Told()))) { yield return Shot("after the pull", m_Tool.Plan, 75); yield break; }
            double off = m_Tool.Plan.ends.Where(e => e.own == end.own).Select(e => (e.at.Flat - to).Length).DefaultIfEmpty(999).Min(); m_To.Is("the road end comes to the pointer", off < 25, FormattableString.Invariant($"{off:0} m beside it"));
            m_To.Is("it grows only a little", m_Tool.Plan.across < was.across * 1.2, FormattableString.Invariant($"{was.across:0} m, now {m_Tool.Plan.across:0} m")); yield return Shot("after the pull", m_Tool.Plan, 75); m_Tool.Set("placed", 0); yield return Empty();
        }
    }
}
