using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Collections;
using Colossal.Mathematics;
using Game.Prefabs;
using Game.Rendering;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Curve = Game.Rendering.OverlayRenderSystem.CurveData;

namespace Instachange
{
    /// <summary>
    /// The level arrows as models of about a hundred triangles each (SolidModel), in place of hundreds of lines (owner, 31 December 2026: "Model them so they have the same look. And make sure to optimize the models, as few triangles as possible while retaining visual fidelity").
    /// Each kind is made once. When the camera moves only one matrix for each arrow is new. The game has no material of its own for this, so there are two ways to paint them. The owner saw both in the game beside the lines and took Unlit, with its sharper rim, on 31 December 2026. Should it fail, the lines are drawn as before.
    /// The points are drawn over the arrows, so with models they get a list of their own that is drawn after them (Top). See docs/game.md, "Overlay".
    /// </summary>
    internal sealed class Models
    {
        /// <summary>Bars: lines, as before. Unlit: a plain material of the render pipeline with a small picture of the colours. Text: the game's material for street names, with the colours at the corners.</summary>
        internal enum Way { Bars, Unlit, Text }
        internal static Way way = Way.Unlit;

        private const int kSteps = 48, kAcross = 64, kRows = 32;
        private readonly World m_World; private readonly Dictionary<int, Kind> m_Kinds = new Dictionary<int, Kind>(); private readonly Dictionary<int, int> m_Rows = new Dictionary<int, int>();
        private sealed class Kind { public Mesh mesh; public float lift, rise; }
        private readonly List<(Kind kind, Matrix4x4 at)> m_Now = new List<(Kind, Matrix4x4)>();
        private Material m_Unlit, m_Text, m_Curves; private Texture2D m_Colours; private Mesh m_Quad; private ComputeBuffer m_Buffer; private RenderingSystem m_Rendering; private bool m_Off, m_Made; private int m_Frame = -1, m_Over;
        private NativeList<Curve> m_Ground, m_Top; private NativeList<OverlayRenderSystem.CustomMeshdData> m_Meshes; private NativeList<OverlayRenderSystem.TextMeshData> m_Texts; private NativeValue<OverlayRenderSystem.BoundsData> m_Bounds;

        public Models(World world) { m_World = world; }
        public bool On => way != Way.Bars && !m_Off && Ready() && Paint != null;
        private Material Paint => way == Way.Text ? m_Text : m_Unlit;
        /// <summary>The lines again, until the game starts anew.</summary>
        private void Drop(Exception e) { m_Off = true; m_Frame = -1; Mod.log.Warn("The arrows are lines again: " + e); }

        private bool Ready()
        {
            if (m_Made) return true; try { Make(); m_Made = true; RenderPipelineManager.beginContextRendering += Render; } catch (Exception e) { m_Off = true; Mod.log.Warn("The arrows stay lines: " + e.Message); } return !m_Off;
        }

        public void Dispose()
        {
            if (!m_Made) return; RenderPipelineManager.beginContextRendering -= Render; foreach (var k in m_Kinds.Values) CoreUtils.Destroy(k.mesh); foreach (var o in new UnityEngine.Object[] { m_Unlit, m_Text, m_Curves, m_Colours, m_Quad }) CoreUtils.Destroy(o); m_Buffer?.Release(); m_Ground.Dispose(); m_Top.Dispose(); m_Meshes.Dispose(); m_Texts.Dispose(); m_Bounds.Dispose();
        }

        private void Make()
        {
            OverlayConfigurationPrefab prefab; using (var query = m_World.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<OverlayConfigurationData>())) prefab = m_World.GetOrCreateSystemManaged<PrefabSystem>().GetSingletonPrefab<OverlayConfigurationPrefab>(query); m_Rendering = m_World.GetOrCreateSystemManaged<RenderingSystem>();
            var lines = prefab.m_CurveMaterial; int queue = lines.renderQueue; Mod.log.Info($"Overlay: {Told(lines)}; solid {Told(prefab.m_SolidObjectMaterial)}; text {Told(prefab.m_TextMaterial)}");
            m_Colours = new Texture2D(kAcross, kRows, TextureFormat.RGBA32, false) { name = "Instachange arrows", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var unlit = Shader.Find("HDRP/Unlit") ?? Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(s => s.name == "HDRP/Unlit"); if (unlit == null) Mod.log.Warn("The game has no HDRP/Unlit");
            else
            {
                m_Unlit = new Material(unlit) { name = "Instachange arrows" }; Set(m_Unlit, "_SurfaceType", 1); Set(m_Unlit, "_BlendMode", 0); Set(m_Unlit, "_TransparentZWrite", 0); Set(m_Unlit, "_ZWrite", 0); Set(m_Unlit, "_DoubleSidedEnable", 1); Set(m_Unlit, "_EnableFogOnTransparent", 0);
                foreach (string name in new[] { "_ZTestTransparent", "_EnableFogOnTransparent", "_TransparentCullMode" }) if (lines.HasProperty(name)) Set(m_Unlit, name, lines.GetFloat(name)); m_Unlit.SetColor("_UnlitColor", Color.white); m_Unlit.SetTexture("_UnlitColorMap", m_Colours); HDMaterial.ValidateMaterial(m_Unlit); m_Unlit.renderQueue = queue + 1;
            }
            if (prefab.m_TextMaterial != null) { m_Text = new Material(prefab.m_TextMaterial) { name = "Instachange arrows", mainTexture = Texture2D.whiteTexture }; Set(m_Text, "_FaceDilate", 1); Set(m_Text, "_GradientScale", 10); Set(m_Text, "_ScaleRatioA", 1); Set(m_Text, "_OutlineWidth", 0); m_Text.renderQueue = queue + 1; }
            m_Curves = new Material(lines) { name = "Instachange points" }; m_Curves.renderQueue = queue + 2;
            m_Quad = new Mesh { name = "Instachange points", vertices = new[] { new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1) }, triangles = new[] { 0, 3, 2, 2, 1, 0, 0, 1, 2, 2, 3, 0 } };
            m_Ground = new NativeList<Curve>(Allocator.Persistent); m_Top = new NativeList<Curve>(Allocator.Persistent); m_Meshes = new NativeList<OverlayRenderSystem.CustomMeshdData>(Allocator.Persistent); m_Texts = new NativeList<OverlayRenderSystem.TextMeshData>(Allocator.Persistent); m_Bounds = new NativeValue<OverlayRenderSystem.BoundsData>(Allocator.Persistent);
        }
        private static void Set(Material m, string name, float value) { if (m.HasProperty(name)) m.SetFloat(name, value); }
        private static string Told(Material m) => m == null ? "none" : $"{m.shader.name}, queue {m.renderQueue}, {string.Join(" ", m.shaderKeywords)}, " + string.Join(" ", new[] { "_SurfaceType", "_RenderQueueType", "_ZWrite", "_ZTestTransparent", "_ZTestDepthEqualForOpaque", "_EnableFogOnTransparent", "_TransparentSortPriority", "_CullMode" }.Where(m.HasProperty).Select(n => FormattableString.Invariant($"{n} {m.GetFloat(n)}")));

        /// <summary>Whether this way can be drawn at all.</summary>
        internal bool Has(Way how) { var was = way; way = how; bool on = On; way = was; return on; }

        /// <summary>All arrows for this frame. False: they have to be drawn as lines.</summary>
        public bool Show(List<Arrows3D.Stood> all) { try { Put(all); return true; } catch (Exception e) { Drop(e); return false; } }

        private void Put(List<Arrows3D.Stood> all)
        {
            m_Now.Clear(); foreach (var a in all) if (a.size > 0.01f)
            {
                var k = Of(a); float3 x = a.side * a.size, y = a.axis * a.size + new float3(0f, k.rise, 0f), z = -a.ahead * a.size, at = a.foot + new float3(0f, k.lift, 0f);
                m_Now.Add((k, new Matrix4x4(new Vector4(x.x, x.y, x.z, 0f), new Vector4(y.x, y.y, y.z, 0f), new Vector4(z.x, z.y, z.z, 0f), new Vector4(at.x, at.y, at.z, 1f))));
            }
            m_Frame = Time.frameCount; m_Over = 0; m_Top.Clear(); m_Ground.Clear(); m_Meshes.Clear(); m_Texts.Clear(); m_Bounds.value = new OverlayRenderSystem.BoundsData { m_CurveBounds = new Bounds3(new float3(1e9f), new float3(-1e9f)) };
        }

        /// <summary>Lines and circles that come to lie on the arrows. Only for this frame, and only what isn't projected.</summary>
        public OverlayRenderSystem.Buffer Top() => new OverlayRenderSystem.Buffer(m_Ground, m_Top, m_Meshes, m_Texts, m_Bounds, 0f, 1f);
        /// <summary>Hands them to the graphics card. After a fault they are missing for this one frame, and then all is drawn as lines.</summary>
        public void Done() { if (m_Frame != Time.frameCount) return; try { Send(); } catch (Exception e) { m_Over = 0; Drop(e); } }

        private void Send()
        {
            if ((m_Over = m_Top.Length) == 0) return; if (m_Buffer != null && m_Buffer.count < m_Over) { m_Buffer.Release(); m_Buffer = null; }
            if (m_Buffer == null) m_Buffer = new ComputeBuffer(Math.Max(64, m_Over * 2), Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<Curve>()) { name = "Instachange points" }; m_Buffer.SetData(m_Top.AsArray(), 0, 0, m_Over); m_Curves.SetBuffer("colossal_OverlayCurveBuffer", m_Buffer);
        }

        private void Render(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (m_Frame != Time.frameCount) return; try { Draw(cameras); } catch (Exception e) { Drop(e); }
        }

        private void Draw(List<Camera> cameras)
        {
            if (m_Rendering.hideOverlay) return; var paint = Paint; var bounds = m_Over > 0 ? RenderingUtils.ToBounds(m_Bounds.value.m_CurveBounds) : default;
            foreach (var camera in cameras)
            {
                if (camera.cameraType != CameraType.Game) continue; if (paint != null) foreach (var a in m_Now) Graphics.DrawMesh(a.kind.mesh, a.at, paint, 0, camera, 0, null, false, false);
                if (m_Over > 0) Graphics.DrawMeshInstancedProcedural(m_Quad, 0, m_Curves, bounds, m_Over, null, ShadowCastingMode.Off, false, 0, camera);
            }
        }

        private Kind Of(Arrows3D.Stood a)
        {
            int key = (a.level + 1000) * 8 + (a.up ? 1 : 0) + (a.off ? 2 : 0) + (a.hot ? 4 : 0); if (m_Kinds.TryGetValue(key, out var k)) return k;
            var model = SolidModel.Of(a.level, a.up); float row = (Row(a) + 0.5f) / kRows; var bars = Arrows3D.Whole(a.level, a.up); int signs = bars.Count(l => l.along < Solid.kFoot - Solid.kGap / 2);
            Func<double, float> across = shade => shade == Solid.kRimShade ? (kSteps + 4.5f) / kAcross : shade == Solid.kBack ? (kSteps + 11.5f) / kAcross : (float)((0.5 + (kSteps - 1) * (shade - Solid.kFillFoot) / (Solid.kFillTop - Solid.kFillFoot)) / kAcross);
            var mesh = new Mesh { name = "Instachange arrow" }; mesh.SetVertices(model.corners.Select(c => new Vector3((float)c.side, (float)c.along, (float)c.near)).ToList()); mesh.SetNormals(model.corners.Select(c => new Vector3(0, 0, 1)).ToList()); mesh.SetColors(model.corners.Select(c => Arrows3D.Tint(a, new Solid.Layer { shade = c.shade }).linear).ToList());
            mesh.SetUVs(0, model.corners.Select(c => new Vector2(across(c.shade), row)).ToList()); mesh.SetUVs(1, model.corners.Select(c => new Vector2(0, 1)).ToList()); mesh.SetTriangles(model.triangles, 0); mesh.RecalculateBounds(); mesh.UploadMeshData(true);
            // The bars lie a hair above each other, all in all half a metre from the foot to the top.
            return m_Kinds[key] = new Kind { mesh = mesh, rise = (float)((bars.Count - signs) * Arrows3D.kEach / Solid.kLength), lift = (float)(signs * Arrows3D.kEach - Solid.kFoot * (bars.Count - signs) * Arrows3D.kEach / Solid.kLength) };
        }

        /// <summary>The colours of one kind of arrow in the picture: the fill from the foot to the top, then the rim, then the back.</summary>
        private int Row(Arrows3D.Stood a)
        {
            Color c(double shade) => Arrows3D.Tint(a, new Solid.Layer { shade = shade }); Color32 one = c(1); int key = one.r << 16 | one.g << 8 | one.b; if (m_Rows.TryGetValue(key, out int row)) return row; row = Math.Min(kRows - 1, m_Rows.Count); m_Rows[key] = row;
            for (int i = 0; i < kAcross; i++) m_Colours.SetPixel(i, row, c(i < kSteps ? Solid.kFillFoot + (Solid.kFillTop - Solid.kFillFoot) * i / (kSteps - 1) : i < kSteps + 8 ? Solid.kRimShade : Solid.kBack)); m_Colours.Apply(false); return row;
        }
    }
}
