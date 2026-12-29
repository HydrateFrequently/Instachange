using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RampSolver;
using Script_ = System.Func<System.Collections.IEnumerator>;

namespace Instachange
{
    // Road ends and roads that bend, done with the player's tool in the game: see Bows, which says what to do and what has to come of it.
    public partial class TestSystem
    {
        private IEnumerable<KeyValuePair<string, Script_>> Bowed()
        {
            Func<string, bool> there = n => Catalog.Tiles.Any(t => t.type == n);
            foreach (var c in Bows.All().Where(c => there(c.Key.Substring(0, c.Key.IndexOf(", ", StringComparison.Ordinal))))) { var script = c.Value; yield return C(c.Key, () => Bowing(script)); }
            foreach (string t in new[] { "Cloverleaf", "Turbine" }.Where(there)) yield return C(t + ", curved, built and taken back", () => TakenBack(t, () => new Lay[0], null, 0, Curved_));
            yield return C("Diamond, curved on a highway, built and taken back", () => TakenBack("Diamond", () => new[] { New().Way(Lay.kHighway, m_Field, 0, -Out, Out) }, null, 0, Curved_));
        }

        private IEnumerator Bowing(Func<Bows, IEnumerable<Bows.Act>> script)
        {
            const int kPictures = 3; string said = null; double? wait = null; int wrong = 0, shown = 0; m_Grabbed = true;
            var bows = new Bows(() => new Bows.Now(m_Tool.choice) { state = Stands(), handles = m_Tool.Handles, grabbed = m_Grabbed, said = said, wait = wait }, (what, ok, detail) => { if (ok == false) wrong++; m_To.Add(what, ok == null ? Results.kLook : ok.Value ? Results.kPass : Results.kFail, string.IsNullOrEmpty(detail) ? null : detail, ok == false ? Told() : null); });
            yield return Find(false); yield return Empty();
            foreach (var a in script(bows))
            {
                // What the last step brought was judged just now. The first times that something is wrong there is a picture of it.
                if (wrong > shown && shown < kPictures && m_Tool.Plan != null) { yield return Shot("wrong", m_Tool.Plan, 75); } shown = wrong; m_Grabbed = true; said = null; wait = null;
                switch (a.kind)
                {
                    case "fresh": yield return Pick(a.name); yield return Aim(m_Field); m_Tool.Set("placed", 1); m_Tool.Set("advanced", 1); yield return Frames(3); yield return Rest(); m_Angle = 75; if (m_Tool.Plan != null) Frame(m_Tool.Plan, 75); yield return Wait(0.7f); break;
                    case "aim": yield return Pick(a.name); yield return Aim(m_Field); break;
                    case "place": m_Hand.Click(); yield return Frames(10); yield return Rest(); m_Angle = 75; if (m_Tool.Plan != null) Frame(m_Tool.Plan, 75); yield return Wait(0.7f); break;
                    case "set": yield return SetTo(a.name, a.value); yield return Rest(20); break;
                    case "turn": m_Hand.turned = 0; m_Hand.turning = true; yield return Frames(3); for (int i = 1; i <= 10; i++) { m_Hand.turned = a.value * i / 10; yield return Frames(2); } m_Hand.turning = false; yield return Frames(3); yield return Rest(20); break;
                    case "road": yield return Put(New().Way(Lay.kHighway, a.from, Instachange.Aim.Compass(a.way), 0, 300).roads); if (m_Layer.Built) break; m_To.Add("the test's own roads stand", Results.kLook, "the game refused them, so this case says nothing about the mod"); yield return Empty(); yield break;
                    case "pull":
                    {
                        var was = m_Tool.Plan; m_Tool.Waited = null; Clock = true; yield return Along(a.at, a.by, (float)a.seconds, a.alone, s => said = s);
                        if (m_Grabbed) { yield return Until(() => m_Tool.Waited != null || m_Tool.Rests && m_Tool.Plan == was, 12); if (m_Tool.Waited != null) wait = m_Tool.WaitedFor; } Clock = false; yield return Rest(20); break;
                    }
                    case "arrow":
                    {
                        var end = m_Tool.Plan?.ends.FirstOrDefault(e => e.own == a.name) ?? default; if (end.own != null) Turn(end.at.Flat, 0, 75); yield return Wait(0.7f); var arrow = m_Tool.Arrows.FirstOrDefault(x => x.AtEnd && x.up == a.value > 0 && !x.off); m_Grabbed = arrow.ramp != null; if (m_Grabbed) yield return Press(arrow);
                        yield return Rest(20); if (m_Tool.Plan != null) Frame(m_Tool.Plan, 75); yield return Wait(0.7f); break;
                    }
                    case "build": yield return Build(false); break;
                    case "picture": yield return Shot(a.name, m_Tool.Plan, 75); break;
                    default: throw new InvalidOperationException("no act " + a.kind);
                }
            }
            if (wrong > shown && m_Tool.Plan != null) yield return Shot("wrong", m_Tool.Plan, 75); m_Tool.Set("placed", 0); yield return Empty();
        }

        /// <summary>Takes what is at a place, moves by way of these places, each within so many seconds, and lets go at the last. said: gets what stands beside the pointer before that.</summary>
        private IEnumerator Along(P at, V[] by, float seconds, bool alone, Action<string> said)
        {
            m_Hand.alone = alone; m_Hand.at = m_Hand.over = at; yield return Frames(3); m_Hand.held = true; m_Hand.Click(); yield return Until(() => m_Tool.Taken != null, 1); m_Grabbed = m_Tool.Taken != null; V was = new V();
            if (m_Grabbed)
            {
                foreach (V to in by) { float from = Now, f = 0; while (f < 1) { f = Math.Min(1, (Now - from) / seconds); m_Hand.at = m_Hand.over = new P(at.Flat + was + (to - was) * f, at.y); yield return null; } was = to; }
                yield return Frames(2); said(m_Tool.AtLimit ?? m_Tool.Unbent ?? m_Tool.Joined);
            }
            m_Hand.held = false; yield return Frames(2); m_Hand.alone = false;
        }

        /// <summary>One end of a road to the side, and the middle of a road where there is one, on what is placed already.</summary>
        private IEnumerator Curved_()
        {
            var end = m_Tool.Handles.FirstOrDefault(h => h.knob == Settings.kStub && h.Swings && h.Second); if (end.knob == null) end = m_Tool.Handles.FirstOrDefault(h => h.knob == Settings.kStub && h.Swings); if (!m_To.Is("there is a road end to pull", end.knob != null)) yield break;
            m_Angle = 75; Frame(m_Tool.Plan, 75); yield return Wait(0.7f); var was = m_Tool.Plan; V way = Outward(was, end); yield return Quick(end.at, new V(way.z, -way.x) * 150, 0.5f); yield return Rest(20); m_To.Is("the road end is pulled to the side", m_Grabbed && m_Tool.Plan != null && m_Tool.Plan.key != was.key);
            var middle = m_Tool.Handles.FirstOrDefault(h => h.knob == Drawn.kBend && h.Second != end.Second); if (middle.knob == null) yield break; was = m_Tool.Plan; way = Outward(was, middle); yield return Quick(middle.at, new V(way.z, -way.x) * 60, 0.5f); yield return Rest(20); m_To.Is("the other road is pulled in its middle", m_Grabbed && m_Tool.Plan != null && m_Tool.Plan.key != was.key);
        }
    }
}
