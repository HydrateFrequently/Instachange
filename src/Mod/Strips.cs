using System;
using System.Collections.Generic;
using System.Reflection;
using Colossal.Collections;
using Colossal.Mathematics;
using Game.Rendering;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Curve = Game.Rendering.OverlayRenderSystem.CurveData;

namespace Instachange
{
    /// <summary>
    /// What the game's overlay draws of the arrows and of the line round the interchange, kept from frame to frame. The overlay forgets all of it after each frame, and to say it again takes the game some millionths of a second for each strip:
    /// the arrows alone have two to six thousand, which was most of the 12 ms that an interchange took that only stood there (owner's log, 31 December 2026). As long as nothing changed the same strips are copied. When the camera moves
    /// they are made anew beside the main thread. The first arrow is made both ways and compared: should the game ever draw a line differently, or keep its strips elsewhere, all goes the game's own way again. See docs/game.md, "Overlay".
    /// </summary>
    internal sealed class Strips
    {
        /// <summary>So much may a number differ from the game's own for the first arrow, and so far may the game's own way back be off, which only has to be one.</summary>
        private const float kSame = 0.02f, kTurned = 0.1f;
        /// <summary>So many strips others can add after ours without the list being moved while ours are still written.</summary>
        private const int kRoom = 8192;

        private struct Layer { public float side, along, near, half, wide, lift; public Color color; }
        /// <summary>One arrow: its layers, and its place in the list, where the shadow below it comes first.</summary>
        private struct Pile { public float3 foot, axis, side, near; public float size; public int first, count, at; }

        private struct Work : IJobParallelFor
        {
            [ReadOnly] public NativeArray<Pile> piles; [ReadOnly] public NativeArray<Layer> layers;
            [NativeDisableParallelForRestriction] public NativeArray<Curve> to, kept;

            public void Execute(int i)
            {
                var p = piles[i]; for (int k = 0; k < p.count; k++) to[p.at + 1 + k] = Strip(p, layers[p.first + k]); NativeArray<Curve>.Copy(to, p.at, kept, p.at, p.count + 1);
            }
        }

        /// <summary>A straight, level line as OverlayRenderSystem.Buffer.DrawLine makes it. All of an arrow point the same way, so there is no turn to work out.</summary>
        private static Curve Strip(in Pile p, in Layer l)
        {
            var c = default(Curve); float half = l.half * p.size, wide = l.wide * p.size, length = 2 * half; if (length < 0.01f) return c; // nothing: a box without a size
            float3 at = p.foot + (p.side * l.side + p.axis * l.along + p.near * l.near) * p.size, f = p.side, r = new float3(f.z, 0f, -f.x); at.y += l.lift; float across = wide, along = half + wide;
            if (length <= 0.1f) { across = math.abs(f.x) * half + wide; along = math.abs(f.z) * half + wide; f = new float3(0f, 0f, 1f); r = new float3(1f, 0f, 0f); }
            float3 a = at - p.side * half, d = at + p.side * half, s = (d - a) / 3f; float x = 1f / across, z = 1f / along;
            c.m_Size = new float2(wide, length); c.m_DashLengths = new float2(0f, length + wide * 2f); c.m_OutlineColor = c.m_FillColor = l.color;
            c.m_Curve = new Matrix4x4(new Vector4(a.x, a.y, a.z, 0f), new Vector4(a.x + s.x, a.y + s.y, a.z + s.z, 1f / 3f), new Vector4(d.x - s.x, d.y - s.y, d.z - s.z, 2f / 3f), new Vector4(d.x, d.y, d.z, 1f));
            c.m_Matrix = new Matrix4x4(new Vector4(r.x * across, 0f, r.z * across, 0f), new Vector4(0f, 1f, 0f, 0f), new Vector4(f.x * along, 0f, f.z * along, 0f), new Vector4(at.x, at.y, at.z, 1f));
            c.m_InverseMatrix = new Matrix4x4(new Vector4(r.x * x, 0f, f.x * z, 0f), new Vector4(0f, 1f, 0f, 0f), new Vector4(r.z * x, 0f, f.z * z, 0f), new Vector4(-(r.x * at.x + r.z * at.z) * x, -at.y, -(f.x * at.x + f.z * at.z) * z, 1f)); return c;
        }

        private readonly OverlayRenderSystem m_System; private readonly Models m_Models; private bool m_Shows;
        internal Models Models => m_Models;
        /// <summary>For what comes to lie on the arrows, after them.</summary>
        public OverlayRenderSystem.Buffer Top(OverlayRenderSystem.Buffer b) => m_Shows ? m_Models.Top() : b;
        private NativeList<Curve> m_Over, m_Ground; private NativeValue<OverlayRenderSystem.BoundsData> m_Bounds;
        private bool m_Off, m_Tried;
        private readonly List<Arrows3D.Stood> m_Last = new List<Arrows3D.Stood>();
        private readonly Dictionary<int, int2> m_Known = new Dictionary<int, int2>();
        private NativeList<Layer> m_Layers; private NativeList<Pile> m_Piles; private NativeList<Curve> m_Arrows, m_Line;
        private Bounds3 m_Around, m_LineAround; private JobHandle m_Work; private int m_From, m_Count; private bool m_Waits;
        private object m_LineOf; private Color m_LineColor;

        public Strips(OverlayRenderSystem system)
        {
            m_System = system; m_Models = new Models(system.World); m_Layers = new NativeList<Layer>(1024, Allocator.Persistent); m_Piles = new NativeList<Pile>(64, Allocator.Persistent); m_Arrows = new NativeList<Curve>(1024, Allocator.Persistent); m_Line = new NativeList<Curve>(256, Allocator.Persistent);
        }
        /// <summary>The lists are there from the first GetBuffer on, not before. False: all goes the game's own way.</summary>
        private bool Ready()
        {
            if (m_Off || m_Over.IsCreated) return !m_Off;
            try { m_Over = Get<NativeList<Curve>>("m_AbsoluteData"); m_Ground = Get<NativeList<Curve>>("m_ProjectedData"); m_Bounds = Get<NativeValue<OverlayRenderSystem.BoundsData>>("m_BoundsData"); IJobParallelForExtensions.EarlyJobInit<Work>(); if (!m_Over.IsCreated || !m_Ground.IsCreated) throw new InvalidOperationException("no lists"); }
            catch (Exception e) { Drop(e.Message); }
            return !m_Off;
        }
        private T Get<T>(string name) => (T)(typeof(OverlayRenderSystem).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance) ?? throw new MissingFieldException(name)).GetValue(m_System);
        private void Drop(string why) { m_Off = true; Mod.log.Warn("The arrows are drawn the slow way: " + why); }

        public void Dispose() { m_Models.Dispose(); m_Work.Complete(); m_Layers.Dispose(); m_Piles.Dispose(); m_Arrows.Dispose(); m_Line.Dispose(); }

        /// <summary>All arrows, the furthest first. b: the overlay of this frame, with nobody else writing.</summary>
        public void Arrows(OverlayRenderSystem.Buffer b, List<Arrows3D.Stood> all)
        {
            if (m_Shows = m_Models.On && m_Models.Show(all)) { m_Last.Clear(); foreach (var a in all) if (a.size > 0.01f) Arrows3D.Shadow(b, a); return; }
            if (all.Count == 0) { m_Last.Clear(); return; } if (Ready() && !m_Tried) { m_Tried = true; if (Differs(b, all[0]) is string no) Drop(no); } if (m_Off) { foreach (var a in all) Arrows3D.Draw(b, a); return; }
            m_Work.Complete(); bool same = all.Count == m_Last.Count; for (int i = 0; same && i < all.Count; i++) same = all[i].Same(m_Last[i]);
            if (same) { if (m_Arrows.Length > 0) { m_Over.AddRange(m_Arrows.AsArray()); Widen(m_Around); } return; }
            m_Last.Clear(); m_Last.AddRange(all); m_Piles.Clear(); m_From = m_Over.Length; var around = new Bounds3(new float3(1e9f), new float3(-1e9f));
            foreach (var a in all)
            {
                if (a.size <= 0.01f) continue; Arrows3D.Shadow(b, a); var p = Of(a); p.at = m_Over.Length - 1 - m_From; m_Piles.Add(p); m_Over.ResizeUninitialized(m_Over.Length + p.count); float3 far = new float3(1f) * (float)(Solid.kLength * 2 * a.size); around |= new Bounds3(a.foot - far, a.foot + far);
            }
            m_Count = m_Over.Length - m_From; m_Arrows.ResizeUninitialized(m_Count); m_Around = around; m_Waits = m_Count > 0; if (m_Waits) Widen(around);
        }

        /// <summary>The last word of a frame: what is still to be made is made while the game goes on, and is there before it is drawn. Always after Arrows, whatever happened since.</summary>
        public void Done()
        {
            if (m_Shows) { m_Shows = false; m_Models.Done(); } if (!m_Waits) return; m_Waits = false; if (m_Over.Capacity < m_Over.Length + kRoom) m_Over.Capacity = m_Over.Length + 2 * kRoom;
            m_Work = new Work { piles = m_Piles.AsArray(), layers = m_Layers.AsArray(), to = m_Over.AsArray().GetSubArray(m_From, m_Count), kept = m_Arrows.AsArray() }.Schedule(m_Piles.Length, 1); m_System.AddBufferWriter(m_Work); JobHandle.ScheduleBatchedJobs();
        }

        /// <summary>The line on the ground. of: what it is made from. draw: draws it, all of it projected.</summary>
        public void Line(object of, Color color, Action draw)
        {
            if (!Ready()) { draw(); return; } if (of == m_LineOf && color == m_LineColor) { if (m_Line.Length > 0) { m_Ground.AddRange(m_Line.AsArray()); Widen(m_LineAround); } return; }
            var was = m_Bounds.value; m_Bounds.value = new OverlayRenderSystem.BoundsData { m_CurveBounds = new Bounds3(new float3(1e9f), new float3(-1e9f)) }; int from = m_Ground.Length; try { draw(); } finally { m_LineAround = m_Bounds.value.m_CurveBounds; m_Bounds.value = was; }
            int n = m_Ground.Length - from; if (n > 0) Widen(m_LineAround); m_Line.Clear(); if (n > 0) m_Line.AddRange(m_Ground.AsArray().GetSubArray(from, n)); m_LineOf = of; m_LineColor = color;
        }

        private void Widen(Bounds3 by) { var all = m_Bounds.value; all.m_CurveBounds |= by; m_Bounds.value = all; }

        private Pile Of(Arrows3D.Stood a)
        {
            int key = (a.level + 1000) * 8 + (a.up ? 1 : 0) + (a.off ? 2 : 0) + (a.hot ? 4 : 0);
            if (!m_Known.TryGetValue(key, out var part))
            {
                part.x = m_Layers.Length; float lift = 0f; foreach (var l in Arrows3D.Whole(a.level, a.up)) { lift += Arrows3D.kEach; m_Layers.Add(new Layer { side = (float)l.side, along = (float)l.along, near = (float)l.near, half = (float)l.half, wide = (float)l.wide, lift = lift, color = Arrows3D.Tint(a, l).linear }); }
                part.y = m_Layers.Length - part.x; m_Known[key] = part;
            }
            return new Pile { foot = a.foot, axis = a.axis, side = a.side, near = -a.ahead, size = a.size, first = part.x, count = part.y };
        }

        /// <summary>Makes one arrow both ways, and says what is not the same.</summary>
        private string Differs(OverlayRenderSystem.Buffer b, Arrows3D.Stood a)
        {
            int from = m_Over.Length; try
            {
                if (a.size < 0.1f) a.size = 1f; Arrows3D.Draw(b, a); var p = Of(a); if (m_Over.Length != from + p.count + 1) return $"{m_Over.Length - from} strips, not {p.count + 1}"; float most = 0, turned = 0;
                for (int k = 0; k < p.count; k++)
                {
                    Curve x = m_Over[from + 1 + k], y = Strip(p, m_Layers[p.first + k]); float colour = 0; for (int i = 0; i < 4; i++) colour = math.max(colour, math.max(math.abs(x.m_FillColor[i] - y.m_FillColor[i]), math.abs(x.m_OutlineColor[i] - y.m_OutlineColor[i])));
                    float size = math.max(math.cmax(math.abs(x.m_Size - y.m_Size)), math.max(math.cmax(math.abs(x.m_DashLengths - y.m_DashLengths)), math.cmax(math.abs(x.m_Roundness - y.m_Roundness)))), style = math.abs(x.m_OutlineWidth - y.m_OutlineWidth) + math.abs(x.m_FillStyle - y.m_FillStyle) + math.abs(x.m_DepthFadeStyle - y.m_DepthFadeStyle);
                    // The ways back aren't compared with each other, but both with the box itself, see Back.
                    turned = math.max(turned, Back(x.m_Matrix, x.m_InverseMatrix));
                    foreach (var (what, far, may) in new[] { ("box", Far(x.m_Matrix, y.m_Matrix), kSame), ("line", Far(x.m_Curve, y.m_Curve), kSame), ("colour", colour, kSame), ("size", size, kSame), ("style", style, kSame), ("box turned back", Back(x.m_Matrix, y.m_InverseMatrix), kSame), ("game's box turned back", turned, kTurned) })
                    {
                        if (!(far <= may)) return FormattableString.Invariant($"strip {k}, {what} differs by {far}"); if (may == kSame) most = math.max(most, far);
                    }
                }
                Mod.log.Info(FormattableString.Invariant($"Arrows are kept between frames, {p.count} strips compared, at most {most:0.00000} off, the game's own {turned:0.00000}")); return null;
            }
            catch (Exception e) { return e.Message; }
            finally { m_Over.ResizeUninitialized(from); }
        }
        /// <summary>How far the corners of a box are, in metres, from where they belong after the way back into it. Not the numbers themselves: a line of a metre has its direction from ends that are rounded to half a millimetre, and turned
        /// round the middle of the map, thousands of metres away, that makes hundredths and tenths which nobody sees at the line.</summary>
        internal static float Back(Matrix4x4 box, Matrix4x4 back)
        {
            double r = 0; for (int c = 0; c < 4; c++)
            {
                double x = c < 2 ? -1 : 1, z = c % 2 * 2 - 1; Func<int, double> at = i => box[i, 0] * x + box[i, 2] * z + box[i, 3]; double px = at(0), py = at(1), pz = at(2);
                for (int j = 0; j < 3; j++) { double off = (double)back[j, 0] * px + (double)back[j, 1] * py + (double)back[j, 2] * pz + back[j, 3] - (j == 0 ? x : j == 1 ? 0 : z); off = Math.Abs(off) * Math.Sqrt((double)box[0, j] * box[0, j] + (double)box[1, j] * box[1, j] + (double)box[2, j] * box[2, j]); if (!(off <= r)) r = off; }
            }
            return (float)r;
        }
        private static float Far(Matrix4x4 a, Matrix4x4 b) { float r = 0; for (int i = 0; i < 16; i++) { float d = math.abs(a[i] - b[i]); if (!(d <= r)) r = d; } return r; }
    }
}
