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

        private static void Stand(Drawn.Arrow a, EyeMap eye, out float3 foot, out float3 axis, out float size)
        {
            float3 up = eye.up, at = Definitions.To(a.moved ?? a.at), from = eye.from;
            size = (float)(Solid.Scale(math.distance(Definitions.To(a.at), from), a.ramp != null, a.room) * (a.moved != null ? a.zoom : 1)); axis = math.normalize(up + new float3(0f, 0.25f, 0f));
            foot = at + Side(eye) * ((float)(a.up ? -Solid.kApart : Solid.kApart) * size) + new float3(0f, kLift, 0f);
        }

        /// <summary>The middle of an arrow with its sign as it stands for this eye.</summary>
        public static float3 Middle(Drawn.Arrow a, Camera eye) { Stand(a, EyeMap.Of(eye), out var foot, out var axis, out float size); return foot + axis * (float)((Solid.Lowest(a.Level) + Solid.kTop) * size / 2); }

        /// <summary>What an arrow covers on the screen with room for any sign, as left, right, lower and upper edge, in its pixels.</summary>
        public static double[] Box(Drawn.Arrow a, EyeMap eye)
        {
            Stand(a, eye, out var foot, out var axis, out float size); float3 side = Side(eye) * (float)(Solid.kWide / 2 * size), top = axis * (float)(Solid.kTop * size); double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
            for (int i = 0; i < 4; i++) { float3 p = foot + (i < 2 ? default : top) + (i % 2 == 0 ? -side : side); var s = eye.At(p.x, p.y, p.z); x0 = Math.Min(x0, s.x); x1 = Math.Max(x1, s.x); y0 = Math.Min(y0, s.y); y1 = Math.Max(y1, s.y); }
            return new[] { x0, x1, y0, y1 };
        }

        /// <summary>How far the pointer is from the middle line of an arrow, in pixels of the screen. half: so far its sides are from that line.</summary>
        public static double Far(Drawn.Arrow a, EyeMap eye, float2 pointer, out double half)
        {
            Stand(a, eye, out var foot, out var axis, out float size); float3 rim = foot + Side(eye) * (float)(Solid.kWide / 2 * size); var m = eye.At(foot.x, foot.y, foot.z); var o = eye.At(rim.x, rim.y, rim.z); half = m.z > 0 ? Away(m, o.x, o.y) : 0; double best = 1e9, low = Solid.Lowest(a.Level);
            for (int i = 0; i <= 6; i++) { float3 p = foot + axis * (float)((low + (Solid.kTop - low) * i / 6) * size); var s = eye.At(p.x, p.y, p.z); if (s.z > 0) best = Math.Min(best, Away(s, pointer.x, pointer.y)); }
            return best;
        }
        private static double Away(EyeMap.Seen s, double x, double y) => Math.Sqrt((s.x - x) * (s.x - x) + (s.y - y) * (s.y - y));

        /// <summary>One arrow as it is drawn in a frame. ahead: along the ground, away from the player.</summary>
        internal struct Stood
        {
            public float3 foot, axis, side, ahead; public float size; public int level; public bool up, off, hot;
            public bool Same(Stood o) => size == o.size && level == o.level && up == o.up && off == o.off && hot == o.hot && Same(foot, o.foot) && Same(axis, o.axis) && Same(side, o.side) && Same(ahead, o.ahead);
            private static bool Same(float3 a, float3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
        }

        private static readonly List<KeyValuePair<float, int>> s_Order = new List<KeyValuePair<float, int>>();
        /// <summary>How all of them are drawn now, the furthest first, so that the nearer ones come to lie on top. over: the one under the pointer.</summary>
        public static void Lay(List<Drawn.Arrow> all, Camera camera, Drawn.Arrow? over, List<Stood> to)
        {
            to.Clear(); if (all.Count == 0) return; var eye = EyeMap.Of(camera); float3 side = Side(eye); s_Order.Clear(); for (int i = 0; i < all.Count; i++) s_Order.Add(new KeyValuePair<float, int>(math.distance(Definitions.To(all[i].at), eye.from), i));
            s_Order.Sort((x, y) => x.Key != y.Key ? y.Key.CompareTo(x.Key) : x.Value.CompareTo(y.Value));
            foreach (var o in s_Order)
            {
                var a = all[o.Value]; bool hot = over != null && over.Value.Same(a); Stand(a, eye, out var foot, out var axis, out float size); size *= (float)Solid.Size(Since(a)); if (hot) size *= 1.15f;
                to.Add(new Stood { foot = foot, axis = axis, side = side, ahead = math.normalizesafe(new float3(axis.x, 0f, axis.z), new float3(0f, 0f, 1f)), size = size, level = a.Level, up = a.up, off = a.off, hot = hot });
            }
        }

        /// <summary>The game's own way, line by line. Strips does the same quicker.</summary>
        public static void Draw(OverlayRenderSystem.Buffer b, Stood a)
        {
            if (a.size <= 0.01f) return; Shadow(b, a); float lift = 0f; float3 near = -a.ahead;
            foreach (var l in Whole(a.level, a.up))
            {
                lift += kEach; var color = Tint(a, l); var at = a.foot + (a.side * (float)l.side + a.axis * (float)l.along + near * (float)l.near) * a.size + new float3(0f, lift, 0f); float wide = (float)l.wide * a.size;
                b.DrawLine(color, color, 0f, 0, new Line3.Segment(at - a.side * ((float)l.half * a.size), at + a.side * ((float)l.half * a.size)), wide, default);
            }
        }
        public static void Shadow(OverlayRenderSystem.Buffer b, Stood a) => b.DrawCircle(new Color(0.05f, 0.08f, 0.1f, 0.45f), a.foot - new float3(0f, 0.5f, 0f), 9f * a.size);
        /// <summary>Each layer lies a hair above the one before, so that none of them flicker where they lie at the same height.</summary>
        public const float kEach = 0.002f;
        public static Color Tint(Stood a, Solid.Layer l) { float[] c = a.off ? s_Off : Solid.Color(a.level); float more = a.hot ? 0.35f : 0f, shade = (float)l.shade; return new Color(Tone(c[0], more, shade), Tone(c[1], more, shade), Tone(c[2], more, shade), 1f); }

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
        public static List<Solid.Layer> Whole(int level, bool up) { int key = up ? level : -level; if (!s_Whole.TryGetValue(key, out var l)) s_Whole[key] = l = Solid.Whole(level, up); return l; }

        private static readonly float[] s_Off = { 0.42f, 0.45f, 0.48f };

        private static float Tone(float v, float more, float shade) => Mathf.Clamp01(Mathf.Lerp(v, 1f, more) * shade);

        /// <summary>To the right as the player sees it, along the ground.</summary>
        private static float3 Side(EyeMap eye) { float3 right = eye.right; return math.normalizesafe(new float3(right.x, 0f, right.z), new float3(1f, 0f, 0f)); }
    }
}
