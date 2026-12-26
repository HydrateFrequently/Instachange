using System;
using System.Threading.Tasks;
using Game;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using RampSolver;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Scripting;

namespace Instachange
{
    /// <summary>
    /// Shows the ditch or the raised land of the preview before it is built. The game draws the land from four pictures of its heights, coarse to fine (TerrainSystem's cascade).
    /// This draws the new shape into a copy of them and lets the land be drawn from that. The heights themselves, which the game counts with and saves, stay as they are, so there
    /// is nothing to put back. See docs/game.md, "The land in the preview".
    /// </summary>
    public sealed partial class LandViewSystem : GameSystemBase
    {
        private static readonly int s_All = Shader.PropertyToID("colossal_TerrainTextureArray"), s_Own = Shader.PropertyToID("_HeightMapArray");
        private TerrainSystem m_Terrain;
        private ToolSystem m_Tools;
        private InterchangeTool m_Tool;
        private RenderTexture m_Copy;
        private Texture2D m_Land;
        private CommandBuffer m_Commands;
        /// <summary>What is drawn now. The next one is worked out beside the game, and until it is there the last one stays.</summary>
        private Relief m_Relief;
        private Ditch m_NextDitch;
        private double m_NextSides = -1;
        private Task<Relief> m_Next;
        private bool m_New, m_On, m_Broken, m_Told;

        /// <summary>The land is shown in its new shape. While something is dragged it can be a moment behind the roads.</summary>
        internal bool Shows => m_On;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate(); m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>(); m_Tools = World.GetOrCreateSystemManaged<ToolSystem>(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); m_Commands = new CommandBuffer { name = "Instachange land" };
        }

        [Preserve]
        protected override void OnDestroy() { Off(); Release(); m_Commands.Release(); base.OnDestroy(); }

        [Preserve]
        protected override void OnUpdate()
        {
            bool active = m_Tools.activeTool == m_Tool; var ditch = active && !m_Broken ? m_Tool.Ditch : null; if (ditch == null) { Off(); if (!active) Release(); return; }
            try
            {
                if (m_Next != null && m_Next.IsCompleted) { var done = m_Next; m_Next = null; Take(done.Result); }
                if (m_Next == null && (m_NextDitch != ditch || m_NextSides != m_Tool.choice.Sides)) Start(ditch, m_Tool.choice.Sides);
                if (m_Relief != null) Draw();
            }
            catch (Exception e) { m_Broken = true; Off(); Release(); Mod.log.Warn("The preview can't show the land, so only its edges are painted: " + e); }
        }

        /// <summary>Works out the shape on other threads, from the heights that the game counts with.</summary>
        private void Start(Ditch ditch, double sides)
        {
            m_NextDitch = ditch; m_NextSides = sides; var data = m_Terrain.GetHeightData(); int2 size = data.resolution.xz; if (!data.isCreated || data.heights.Length != size.x * size.y) return;
            float2 per = size / m_Terrain.playableArea, off = m_Terrain.playableOffset, range = m_Terrain.heightScaleOffset; ditch.Area(sides, out var from, out var to);
            int2 a = math.max(0, (int2)math.floor((new float2((float)from.x, (float)from.z) - off) * per)), n = math.min(size, (int2)math.ceil((new float2((float)to.x, (float)to.z) - off) * per)) - a; if (math.any(n < 2)) { Off(); m_NextDitch = ditch; return; } // outside of the map
            var now = new ushort[n.x * n.y]; for (int z = 0; z < n.y; z++) NativeArray<ushort>.Copy(data.heights, a.x + (a.y + z) * size.x, now, z * n.x, n.x);
            var first = new V(off.x + 0.5 / per.x, off.y + 0.5 / per.y); var step = new V(1 / per.x, 1 / per.y); m_Next = Task.Run(() => new Relief(ditch, sides, a.x, a.y, n.x, n.y, now, first, step, range.x + range.y, range.y));
        }

        private void Take(Relief relief)
        {
            if (m_Land != null) UnityEngine.Object.Destroy(m_Land); m_Land = new Texture2D(relief.wide, relief.deep, GraphicsFormat.R16_UNorm, TextureCreationFlags.None) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            m_Land.SetPixelData(relief.heights, 0); m_Land.Apply(false); m_Relief = relief; m_New = true;
            if (!m_Told) { m_Told = true; Mod.log.Info($"Land: the preview shows it, {relief.wide} x {relief.deep} places in {relief.parts.Count} parts"); }
        }

        private void Draw()
        {
            if (!(m_Terrain.GetCascadeTexture() is RenderTexture real)) return;
            if (m_Copy == null || m_Copy.width != real.width || m_Copy.height != real.height)
            {
                Release(false); m_Copy = new RenderTexture(real.descriptor) { name = "Instachange land", filterMode = real.filterMode, wrapMode = real.wrapMode, hideFlags = HideFlags.HideAndDontSave }; m_Copy.Create(); m_New = true;
            }
            // Only what the game has drawn anew in this frame, or all when the shape is a new one.
            bool all = m_New || !m_On; var areas = m_Terrain.heightMapSliceArea; var drawn = m_Terrain.heightMapSliceUpdated; m_New = false; m_Commands.Clear(); bool any = false;
            float2 per = new float2(real.width, real.height) / m_Terrain.playableArea, from = new float2(m_Relief.x, m_Relief.z) / per + m_Terrain.playableOffset, size = new float2(m_Relief.wide, m_Relief.deep) / per;
            for (int i = 0; i < areas.Length; i++)
            {
                if (!all && !(m_Terrain.heightMapRenderRequired && drawn[i])) continue; any = true; m_Commands.CopyTexture(real, i, 0, m_Copy, i, 0);
                float2 corner = areas[i].xy, wide = areas[i].zw - corner; if (math.any(wide <= 0f)) continue; bool set = false; float2 pixels = new float2(real.width, real.height) / wide;
                foreach (var p in m_Relief.parts)
                {
                    float2 a = math.clamp(math.floor((from + new float2(p[0], p[1]) / per - corner) * pixels), 0f, new float2(real.width, real.height)), b = math.clamp(math.ceil((from + new float2(p[0] + p[2], p[1] + p[3]) / per - corner) * pixels), 0f, new float2(real.width, real.height)); if (math.any(b <= a)) continue;
                    if (!set) { set = true; m_Commands.SetRenderTarget(new RenderTargetIdentifier(m_Copy), 0, CubemapFace.Unknown, i); }
                    m_Commands.EnableScissorRect(new Rect(a.x, a.y, b.x - a.x, b.y - a.y)); m_Commands.Blit(m_Land, BuiltinRenderTextureType.CurrentActive, wide / size, (corner - from) / size);
                }
                if (set) m_Commands.DisableScissorRect();
            }
            if (any) Graphics.ExecuteCommandBuffer(m_Commands); m_On = true; Use(m_Copy);
        }

        /// <summary>What the land is drawn from, and what grass and paint are laid on.</summary>
        private static void Use(Texture heights)
        {
            Shader.SetGlobalTexture(s_All, heights); var surface = TerrainSurface.GetValidSurface(); if (surface == null) return; surface.CascadeTexture = heights; if (surface.material != null) surface.material.SetTexture(s_Own, heights);
        }

        private void Off()
        {
            m_Relief = null; m_NextDitch = null; m_Next = null; if (!m_On) return; m_On = false; var real = m_Terrain.GetCascadeTexture(); if (real != null) Use(real);
        }

        /// <summary>The copy is large, so it is only there while the tool is.</summary>
        private void Release(bool land = true)
        {
            if (m_Copy != null) { m_Copy.Release(); UnityEngine.Object.Destroy(m_Copy); m_Copy = null; } if (land && m_Land != null) { UnityEngine.Object.Destroy(m_Land); m_Land = null; }
        }
    }
}
