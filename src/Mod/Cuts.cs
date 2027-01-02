using System;
using System.Collections.Generic;
using System.Reflection;
using Colossal.Mathematics;
using Game.Areas;
using Game.Net;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using LaneFlags = Game.Simulation.TerrainSystem.LaneFlags;
using LaneSection = Game.Simulation.TerrainSystem.LaneSection;

namespace Instachange
{
    /// <summary>
    /// What the roads cut out of the land while the preview is there. The game cuts each built road out of the land and draws the road in the gap, so a hidden old road leaves a hole, and it cuts none for the roads of a preview. This draws the same cuts without those of the old roads that are hidden and with
    /// those of the roads that are shown. Only for the picture: it changes nothing in the city. Where anything is not as it was in the game, the game's own cuts stay. See docs/game.md, "The land in the preview".
    /// </summary>
    internal sealed class Cuts
    {
        private static readonly int s_Roads = Shader.PropertyToID("_RoadData"), s_Eye = Shader.PropertyToID("_ClipOffset");
        private const BindingFlags kOwn = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        /// <summary>One cut, as the game's shader reads it (TerrainSystem.ClipMapDraw).</summary>
        private struct Cut { public float4x3 left, right; public float height, way; }
        private const int kSize = 104;

        private readonly TerrainSystem m_Terrain; private readonly ToolSystem m_Tools; private readonly RenderingSystem m_Rendering;
        private readonly FieldInfo m_Now = typeof(TerrainSystem).GetField("m_CurrentClipMap", kOwn), m_Paint = typeof(TerrainSystem).GetField("m_ClipMaterial", kOwn), m_Shape = typeof(TerrainSystem).GetField("m_ClipMesh", kOwn); private readonly PropertyInfo m_Areas = typeof(TerrainSystem).GetProperty("areaClipMesh", kOwn), m_Made = typeof(TerrainSystem).GetProperty("clipMapBuffer", kOwn);
        /// <summary>First the game's own cuts, then those of the preview.</summary>
        private ComputeBuffer m_All; private Cut[] m_Built = new Cut[0]; private float2[] m_Middles = new float2[0]; private int m_Count, m_Shown;
        private readonly List<int> m_Gone = new List<int>(); private readonly List<LaneSection> m_Hidden = new List<LaneSection>(), m_New = new List<LaneSection>();
        private bool m_On, m_Look, m_Broken, m_Stale = true, m_Said; private TerrainSurface m_Surface; private readonly Action<CommandBuffer, HDCamera> m_Mine; private Action<CommandBuffer, HDCamera> m_Theirs;

        /// <summary>The land is cut like that now.</summary>
        public bool On => m_On && !m_Broken; public bool Broken => m_Broken;
        /// <summary>For the test in the game: so many cuts of hidden roads there are, so many of them were found among the game's, and so many the preview has.</summary>
        public int Hidden => m_Hidden.Count; public int Gone => m_Gone.Count; public int Shown => m_Shown;

        public Cuts(World world) { m_Terrain = world.GetOrCreateSystemManaged<TerrainSystem>(); m_Tools = world.GetOrCreateSystemManaged<ToolSystem>(); m_Rendering = world.GetOrCreateSystemManaged<RenderingSystem>(); m_Mine = Draw; m_Broken = m_Now == null || m_Paint == null || m_Shape == null || m_Areas == null || m_Made == null; if (m_Broken) Mod.log.Warn("Land: the game cuts its roads out in another way than it did, so an old road that is hidden can leave a hole"); }

        /// <summary>From now on. hidden: the parts of the roads that are not drawn. shown: those of the preview's roads. same: the hidden ones are those of last time.</summary>
        public void Set(List<LaneSection> hidden, List<LaneSection> shown, bool same)
        {
            if (m_Broken) return; var surface = TerrainSurface.GetValidSurface(); if (surface == null) return; if (!same || !m_On) { Keep(m_Hidden, hidden); m_Look = true; } Keep(m_New, shown);
            try { Fill(m_Stale || !m_On); } catch (Exception e) { Wrong(e); return; }
            if (m_Surface != surface || surface.RenderClipAreas != m_Mine) { if (surface.RenderClipAreas == null) return; m_Surface = surface; m_Theirs = surface.RenderClipAreas; surface.RenderClipAreas = m_Mine; } m_On = true;
            if (!m_Said) { m_Said = true; Mod.log.Info($"Land: the roads of the preview are cut out of it, {m_Shown} parts, and {m_Gone.Count} of {m_Hidden.Count} hidden ones are not"); }
        }

        private static void Keep(List<LaneSection> to, List<LaneSection> from) { to.Clear(); foreach (var s in from) if ((s.m_Flags & LaneFlags.ClipTerrain) != 0) to.Add(s); }

        /// <summary>The game's own cuts again.</summary>
        public void Off() { m_On = false; m_Stale = true; if (m_Surface != null && m_Surface.RenderClipAreas == m_Mine) m_Surface.RenderClipAreas = m_Theirs; m_Surface = null; m_Theirs = null; m_Hidden.Clear(); m_New.Clear(); m_Gone.Clear(); }

        public void Release() { Off(); m_All?.Release(); m_All = null; m_Built = new Cut[0]; m_Count = m_Shown = 0; }

        private void Wrong(Exception e) { if (!m_Broken) Mod.log.Warn("Land: an old road that is hidden can leave a hole: " + e); m_Broken = true; Off(); }

        private static Cut Of(LaneSection s)
        {
            float low = s.m_ClipOffset.x - Sections.kCut, high = s.m_ClipOffset.y + Sections.kCut; s.m_Left.c1 += low; s.m_Right.c1 += low; return new Cut { left = s.m_Left, right = s.m_Right, height = high - low, way = (s.m_Flags & LaneFlags.InverseClipOffset) != 0 ? -1f : 1f };
        }

        /// <summary>all: the game has worked out its own anew, or this begins. Otherwise only what differs from last time is written.</summary>
        private void Fill(bool all)
        {
            if (all)
            {
                // Asking for the game's buffer marks its cuts as seen: it is gone again as soon as they change.
                m_Made.GetValue(m_Terrain); var roads = m_Terrain.GetRoads(); if (m_Built.Length < roads.Length) { m_Built = new Cut[roads.Length + roads.Length / 8 + 64]; m_Middles = new float2[m_Built.Length]; } m_Count = 0; for (int i = 0; i < roads.Length; i++) { var s = roads[i]; if ((s.m_Flags & LaneFlags.ClipTerrain) != 0) { m_Built[m_Count] = Of(s); m_Middles[m_Count] = Middle(m_Built[m_Count]); m_Count++; } }
                m_Gone.Clear();
            }
            int room = m_Count + m_New.Count; if (m_All == null || m_All.count < room) { m_All?.Release(); m_All = new ComputeBuffer(room + 2048, kSize); all = true; m_Gone.Clear(); } if (all && m_Count > 0) m_All.SetData(m_Built, 0, 0, m_Count); m_Stale = false;
            // What was taken out comes back, unless it still has to be out.
            if (all || m_Look) { m_Look = false; var gone = Find(); s_One[0] = default; var was = new HashSet<int>(m_Gone); foreach (int i in gone) if (!was.Contains(i)) m_All.SetData(s_One, 0, i, 1); foreach (int i in m_Gone) if (!gone.Contains(i)) m_All.SetData(m_Built, i, i, 1); m_Gone.Clear(); m_Gone.AddRange(gone); }
            if (m_Fresh.Length < m_New.Count) m_Fresh = new Cut[m_New.Count + 256]; for (int i = 0; i < m_New.Count; i++) m_Fresh[i] = Of(m_New[i]); if (m_New.Count > 0) m_All.SetData(m_Fresh, 0, m_Count, m_New.Count); m_Shown = m_New.Count;
        }
        private readonly Dictionary<int2, List<Cut>> m_Sections = new Dictionary<int2, List<Cut>>(); private Cut[] m_Fresh = new Cut[256]; private static readonly Cut[] s_One = new Cut[1];

        /// <summary>Which of the game's cuts are those of the hidden roads. It keeps no names of them, so by place.</summary>
        private HashSet<int> Find()
        {
            var r = new HashSet<int>(); m_Sections.Clear(); if (m_Hidden.Count == 0) return r; float2 from = float.MaxValue, to = float.MinValue; foreach (var s in m_Hidden) { var c = Of(s); float2 at = Middle(c); from = math.min(from, at); to = math.max(to, at); int2 cell = (int2)math.floor(at); if (!m_Sections.TryGetValue(cell, out var l)) m_Sections[cell] = l = new List<Cut>(); l.Add(c); }
            from -= 1f; to += 1f;
            for (int i = 0; i < m_Count; i++)
            {
                float2 at = m_Middles[i]; if (!(at.x >= from.x && at.y >= from.y && at.x <= to.x && at.y <= to.y)) continue; int2 a = (int2)math.floor(at - 0.05f), b = (int2)math.floor(at + 0.05f); bool same = false;
                for (int x = a.x; x <= b.x && !same; x++) for (int z = a.y; z <= b.y && !same; z++) if (m_Sections.TryGetValue(new int2(x, z), out var l)) foreach (var c in l) if (Near(c.left, m_Built[i].left) && Near(c.right, m_Built[i].right)) { same = true; break; } if (same) r.Add(i);
            }
            return r;
        }

        private static float2 Middle(Cut c) => new float2(c.left.c0.x + c.left.c0.w + c.right.c0.x + c.right.c0.w, c.left.c2.x + c.left.c2.w + c.right.c2.x + c.right.c2.w) / 4f;
        private static bool Near(float4x3 a, float4x3 b) => math.all(math.abs(a.c0 - b.c0) < 0.05f) && math.all(math.abs(a.c1 - b.c1) < 0.05f) && math.all(math.abs(a.c2 - b.c2) < 0.05f);

        /// <summary>In place of the game's own (TerrainSystem, RenderClipAreas): the same, only from the other list.</summary>
        private void Draw(CommandBuffer cmd, HDCamera camera)
        {
            if (m_On && !m_Broken) try
            {
                if (m_Now.GetValue(m_Terrain) == null) Fill(true); var paint = (Material)m_Paint.GetValue(m_Terrain); var eye = camera.camera; paint.SetBuffer(s_Roads, m_All); paint.SetVector(s_Eye, new float4(eye.transform.position, math.tan(math.radians(eye.fieldOfView) * 0.5f) * 0.002f)); int n = m_Count + m_Shown;
                if (n > 0) cmd.DrawMeshInstancedProcedural((Mesh)m_Shape.GetValue(m_Terrain), 0, paint, 0, n); if (m_Rendering.hideOverlay || m_Tools.activeTool == null || (m_Tools.activeTool.requireAreas & AreaTypeMask.Surfaces) == 0) cmd.DrawMesh((Mesh)m_Areas.GetValue(m_Terrain), Matrix4x4.identity, paint, 0, 2);
                cmd.DrawProcedural(Matrix4x4.identity, paint, 3, MeshTopology.Triangles, 3, 1); return;
            }
            catch (Exception e) { if (!m_Broken) Mod.log.Warn("Land: an old road that is hidden can leave a hole: " + e); m_Broken = true; }
            m_Theirs?.Invoke(cmd, camera);
        }
    }
}
