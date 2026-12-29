using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Rendering;
using RampSolver;
using Unity.Mathematics;
using UnityEngine;

namespace Instachange
{
    /// <summary>
    /// Draws the arrows that take a road up or down, and finds the one under the pointer. They stand upright, and lean away from the eye by as much as it
    /// looks down, so that they are arrows from straight above too.
    /// </summary>
    internal static class Arrows3D
    {
        private const float kLift = 1.5f;

        private static void Stand(Drawn.Arrow a, Camera eye, out float3 foot, out float3 axis, out float size)
        {
            float3 up = eye.transform.up, at = Definitions.To(a.moved ?? a.at), from = eye.transform.position;
            size = (float)(Solid.Scale(math.distance(Definitions.To(a.at), from), a.ramp != null, a.room) * (a.moved != null ? a.zoom : 1)); axis = math.normalize(up + new float3(0f, 0.25f, 0f));
            foot = at + Side(eye) * ((float)(a.up ? -Solid.kApart : Solid.kApart) * size) + new float3(0f, kLift, 0f);
        }

        /// <summary>The middle of an arrow with its sign as it stands for this eye.</summary>
        public static float3 Middle(Drawn.Arrow a, Camera eye) { Stand(a, eye, out var foot, out var axis, out float size); return foot + axis * (float)((Solid.Lowest(a.Level) + Solid.kTop) * size / 2); }

        /// <summary>What an arrow covers on the screen with room for any sign, as left, right, lower and upper edge, in its pixels.</summary>
        public static double[] Box(Drawn.Arrow a, Camera eye)
        {
            Stand(a, eye, out var foot, out var axis, out float size); float3 side = Side(eye) * (float)(Solid.kWide / 2 * size), top = axis * (float)(Solid.kTop * size); double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
            foreach (float3 p in new[] { foot - side, foot + side, foot + top - side, foot + top + side }) { var s = eye.WorldToScreenPoint(p); x0 = Math.Min(x0, s.x); x1 = Math.Max(x1, s.x); y0 = Math.Min(y0, s.y); y1 = Math.Max(y1, s.y); }
            return new[] { x0, x1, y0, y1 };
        }

        /// <summary>How far the pointer is from the middle line of an arrow, in pixels of the screen. half: so far its sides are from that line.</summary>
        public static double Far(Drawn.Arrow a, Camera eye, float2 pointer, out double half)
        {
            Stand(a, eye, out var foot, out var axis, out float size); var m = eye.WorldToScreenPoint(foot); half = m.z > 0f ? math.distance(new float2(m.x, m.y), ((float3)eye.WorldToScreenPoint(foot + Side(eye) * (float)(Solid.kWide / 2 * size))).xy) : 0; double best = 1e9, low = Solid.Lowest(a.Level);
            for (int i = 0; i <= 6; i++) { var s = eye.WorldToScreenPoint(foot + axis * (float)((low + (Solid.kTop - low) * i / 6) * size)); if (s.z > 0f) best = Math.Min(best, math.distance(new float2(s.x, s.y), pointer)); }
            return best;
        }

        public static void Draw(OverlayRenderSystem.Buffer b, Drawn.Arrow a, Camera eye, bool hot)
        {
            Stand(a, eye, out var foot, out var axis, out float size); float3 ahead = math.normalizesafe(new float3(axis.x, 0f, axis.z), new float3(0f, 0f, 1f));
            int level = a.Level; size *= (float)Solid.Size(Since(a)); if (hot) size *= 1.15f; if (size <= 0.01f) return; float3 side = Side(eye);
            b.DrawCircle(new Color(0.05f, 0.08f, 0.1f, 0.45f), foot - new float3(0f, 0.5f, 0f), 9f * size); Pile(b, Whole(level, a.up), foot, axis, side, -ahead, size, a.off ? s_Off : Solid.Color(level), hot);
        }

        private struct Shown { public float from, last; }
        private static readonly Dictionary<string, Shown> s_Shown = new Dictionary<string, Shown>();
        /// <summary>An arrow that was gone for no longer than this, in seconds, while the solver looked for another plan, does not come up again.</summary>
        private const float kGone = 2f;

        /// <summary>For how many seconds an arrow has been on the map.</summary>
        private static float Since(Drawn.Arrow a)
        {
            string key = a.ramp + (a.first ? " first" : " second") + (a.up ? " up" : " down"); float now = Time.realtimeSinceStartup; if (!s_Shown.TryGetValue(key, out var s) || now - s.last > kGone) s.from = now;
            s.last = now; s_Shown[key] = s; return now - s.from;
        }

        private static readonly Dictionary<int, List<Solid.Layer>> s_Whole = new Dictionary<int, List<Solid.Layer>>();
        private static List<Solid.Layer> Whole(int level, bool up) { int key = up ? level : -level; if (!s_Whole.TryGetValue(key, out var l)) s_Whole[key] = l = Solid.Whole(level, up); return l; }

        private static void Pile(OverlayRenderSystem.Buffer b, List<Solid.Layer> layers, float3 foot, float3 axis, float3 side, float3 near, float size, float[] c, bool hot)
        {
            float more = hot ? 0.35f : 0f, lift = 0f;
            foreach (var l in layers)
            {
                // Each a hair above the one before, so that none of them flicker where they lie at the same height.
                lift += 0.002f; float shade = (float)l.shade; var color = new Color(Tone(c[0], more, shade), Tone(c[1], more, shade), Tone(c[2], more, shade), 1f);
                var at = foot + (side * (float)l.side + axis * (float)l.along + near * (float)l.near) * size + new float3(0f, lift, 0f); float wide = (float)l.wide * size;
                b.DrawLine(color, color, 0f, 0, new Line3.Segment(at - side * ((float)l.half * size), at + side * ((float)l.half * size)), wide, default);
            }
        }

        private static readonly float[] s_Off = { 0.42f, 0.45f, 0.48f };

        private static float Tone(float v, float more, float shade) => Mathf.Clamp01(Mathf.Lerp(v, 1f, more) * shade);

        /// <summary>To the right as the player sees it, along the ground.</summary>
        private static float3 Side(Camera eye) { float3 right = eye.transform.right; return math.normalizesafe(new float3(right.x, 0f, right.z), new float3(1f, 0f, 0f)); }
    }
}
