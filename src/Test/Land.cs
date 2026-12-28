using System;
using System.Collections;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Prefabs;
using Game.Simulation;
using RampSolver;
using Unity.Mathematics;
using UnityEngine;

namespace Instachange
{
    // The land that the test builds on, given back as it was whenever the test's roads go. An interchange with a ditch or with raised land shapes the land's own map (Digging), and that stays when its
    // roads are taken away. So the cuttings and banks of one case lay in the way of all the later ones (seen by the owner, 28 December 2026).
    public partial class TestSystem
    {
        /// <summary>A place for the test and how high it is. map: every place of the land's own map there, in the order in which Digging.Change goes through it. seen: what the game counts with, roads and all.</summary>
        private sealed class Site { public V from, to; public List<double> map; public double[] seen; }

        private const double kBeyond = 300, kSeen = 60, kOff = 0.5;
        private Site m_FieldLand, m_HillLand;
        private int m_Backs;

        /// <summary>Takes note of the land while nothing of the test stands on it. half: how far out it is noted, and some more, because the ends of roads can reach further than the place that was looked for.</summary>
        private Site Noted(V middle, double half)
        {
            var s = new Site { from = middle - new V(half + kBeyond, half + kBeyond), to = middle + new V(half + kBeyond, half + kBeyond), map = new List<double>() };
            if (Digging.Change(World, s.from, s.to, (p, now) => { s.map.Add(now); return now; }) < 0) { m_To.Add("the land can be noted", Results.kLook, "it could not be read, so cuttings and banks stay"); return null; }
            s.seen = Seen(s); return s;
        }

        private double[] Seen(Site s) { var city = Here; var r = new List<double>(); for (double x = s.from.x; x <= s.to.x; x += kSeen) for (double z = s.from.z; z <= s.to.z; z += kSeen) r.Add(city.Ground(new V(x, z))); return r.ToArray(); }

        /// <summary>How far the land is from what was noted, at the worst place.</summary>
        private double Worst(Site s) { var now = Seen(s); double worst = 0; for (int i = 0; i < now.Length && i < s.seen.Length; i++) worst = Math.Max(worst, Math.Abs(now[i] - s.seen[i])); return worst; }

        /// <summary>Gives the field and the hill their land back. Never in a city of the player's own: nothing is noted there.</summary>
        private IEnumerator Restore()
        {
            if (m_Order.mine) yield break; if (m_HasField && m_FieldLand != null) yield return Restore(m_FieldLand, "field"); if (m_HasHill && m_HillLand != null) yield return Restore(m_HillLand, "hill");
        }

        private IEnumerator Restore(Site s, string what)
        {
            // One step of the map is about 6 cm. Less than two of them are left alone, or rounding would have the whole place drawn again after every case.
            int i = 0, changed = Digging.Change(World, s.from, s.to, (p, now) => { double was = i < s.map.Count ? s.map[i] : now; i++; return Math.Abs(was - now) > 0.1 ? was : now; });
            // The game reads new heights back a few frames later, also those beside roads that have just gone.
            yield return Until(() => Worst(s) < kOff, changed > 0 ? 20 : 3); double off = Worst(s);
            if (changed <= 0 && off < kOff) yield break;
            if (off >= kOff)
            {
                // The map is right and what the game counts with is not: a brush that changes nothing has it look again.
                float2 a = new float2((float)s.from.x, (float)s.from.z), b = new float2((float)s.to.x, (float)s.to.z), middle = (a + b) / 2;
                World.GetOrCreateSystemManaged<TerrainSystem>().ApplyBrush(TerraformingType.Shift, new Bounds2(a, b), new Game.Tools.Brush { m_Position = new float3(middle.x, 0f, middle.y), m_Size = math.cmax(b - a), m_Strength = 1f, m_Opacity = 1f }, Texture2D.blackTexture);
                yield return Until(() => Worst(s) < kOff, 10); double left = Worst(s);
                if (left >= kOff) { m_To.Add("the land is as before", Results.kLook, FormattableString.Invariant($"the {what} is still up to {left:0.0} m off, so what is refused later may be the land's fault")); s.seen = Seen(s); } // told once
            }
            yield return Frames(10); m_Backs++; Setup("Land put back", m_Backs + (m_Backs == 1 ? " time" : " times")); Mod.log.Info(FormattableString.Invariant($"Test: the {what} has its land back, {changed} places of the map, {off:0.0} m off before the last look"));
        }
    }
}
