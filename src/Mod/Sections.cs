using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using Unity.Entities;
using Unity.Mathematics;
using NetPart = Game.Net.Segment;
using Flags = Game.Prefabs.CompositionFlags;
using LaneFlags = Game.Simulation.TerrainSystem.LaneFlags;
using LaneSection = Game.Simulation.TerrainSystem.LaneSection;

namespace Instachange
{
    /// <summary>
    /// The parts of a road that move and cut the land, as the game works them out for roads that are built (TerrainSystem.CullRoadsJob). It leaves those of a preview out, so this does the same for them. See docs/game.md, "The land in the preview".
    /// </summary>
    internal static class Sections
    {
        /// <summary>At this height, up or down, nothing is moved.</summary>
        public const float kNone = 1000000f;
        /// <summary>What the game cuts out of the land reaches so far below and above the surface of the road (GenerateClipDataJob).</summary>
        public const float kCut = 0.3f;

        /// <summary>Adds those of one road, with its two ends.</summary>
        public static void Of(EntityManager all, Entity road, List<LaneSection> to)
        {
            var type = all.GetComponentData<PrefabRef>(road).m_Prefab; if (!all.HasComponent<NetGeometryData>(type) || !all.HasComponent<NetData>(type)) return; var part = new Part { to = to, shape = all.GetComponentData<NetGeometryData>(type), beside = NetUtils.GetTerrainSmoothingWidth(all.GetComponentData<NetData>(type)) };
            if ((part.shape.m_Flags & GeometryFlags.ClipTerrain) != 0) part.flags |= LaneFlags.ClipTerrain; if ((part.shape.m_Flags & GeometryFlags.FlattenTerrain) != 0) part.flags |= LaneFlags.ShiftTerrain; if (part.flags == 0) return;
            var kinds = all.GetComponentData<Composition>(road); var edge = all.GetComponentData<EdgeGeometry>(road);
            if (math.any(edge.m_Start.m_Length + edge.m_End.m_Length > 0.1f) && Kind(all, kinds.m_Edge, ref part)) { if (Tunnel(part.kind)) part.flags |= LaneFlags.InverseClipOffset; part.Add(edge.m_Start, true); part.Add(edge.m_End, false); part.flags &= ~LaneFlags.InverseClipOffset; }
            var start = all.GetComponentData<StartNodeGeometry>(road).m_Geometry; if (Long(start) && Kind(all, kinds.m_StartNode, ref part)) End(part, start);
            var end = all.GetComponentData<EndNodeGeometry>(road).m_Geometry; if (Long(end) && Kind(all, kinds.m_EndNode, ref part)) End(part, end);
        }

        private static bool Long(EdgeNodeGeometry g) => math.any(g.m_Left.m_Length > 0.05f) || math.any(g.m_Right.m_Length > 0.05f);
        private static bool Tunnel(NetCompositionData k) => (k.m_Flags.m_General & Flags.General.Tunnel) != 0;
        private static bool Elevated(NetCompositionData k) => (k.m_Flags.m_General & Flags.General.Elevated) != 0;

        private static bool Kind(EntityManager all, Entity e, ref Part part)
        {
            if (!all.HasComponent<NetCompositionData>(e)) return false; part.kind = all.GetComponentData<NetCompositionData>(e); part.more = all.HasComponent<TerrainComposition>(e) ? all.GetComponentData<TerrainComposition>(e) : default; return true;
        }

        /// <summary>The end of a road at a node: two halves side by side, or four where the road goes on past the middle. Where it changes there from a bridge or a wall to the ground, the far half is that of the other kind.</summary>
        private static void End(Part part, EdgeNodeGeometry g)
        {
            NetPart a = g.m_Left, b;
            if (g.m_MiddleRadius <= 0f)
            {
                if (math.lengthsq(g.m_Left.m_Right.d - g.m_Right.m_Left.d) <= 0.0001f) { a.m_Right = g.m_Middle; part.Add(a, true, LaneFlags.MiddleRight); a.m_Left = g.m_Middle; a.m_Right = g.m_Right.m_Right; part.Add(a, true, LaneFlags.MiddleLeft); return; }
                part.Add(a, true, LaneFlags.MiddleRight); a.m_Left = a.m_Right; a.m_Right = g.m_Middle; part.Add(a, true, LaneFlags.MiddleLeft | LaneFlags.MiddleRight);
                b = g.m_Right; part.Add(b, true, LaneFlags.MiddleLeft); b.m_Right = b.m_Left; b.m_Left = g.m_Middle; part.Add(b, true, LaneFlags.MiddleLeft | LaneFlags.MiddleRight); return;
            }
            var far = part; float left = 0f, right = 0f; Flags.Side l = part.kind.m_Flags.m_Left, r = part.kind.m_Flags.m_Right, was = l | r; var general = part.kind.m_Flags.m_General; const Flags.Side high = Flags.Side.HighTransition, low = Flags.Side.LowTransition;
            if (Elevated(part.kind) || Tunnel(part.kind))
            {
                bool tunnel = !Elevated(part.kind); var one = tunnel ? Flags.General.Tunnel : Flags.General.Elevated; var wall = tunnel ? Flags.Side.Lowered : Flags.Side.Raised; if (tunnel) part.flags |= LaneFlags.InverseClipOffset;
                if ((l & high) != 0) { l &= ~high; general &= ~one; left = 1f; } else if ((l & low) != 0) { l = l & ~low | wall; general &= ~one; left = 1f; }
                if ((r & high) != 0) { r &= ~high; general &= ~one; right = 1f; } else if ((r & low) != 0) { r = r & ~low | wall; general &= ~one; right = 1f; }
                if (tunnel && (was & (high | low)) != 0) part.flags &= ~LaneFlags.InverseClipOffset; far.flags = part.flags;
            }
            else { if (Lower(ref l)) left = 1f; if (Lower(ref r)) right = 1f; }
            far.kind.m_Flags.m_Left = l; far.kind.m_Flags.m_Right = r; far.kind.m_Flags.m_General = general;
            left *= part.kind.m_SyncVertexOffsetsLeft.x * math.distance(g.m_Left.m_Left.a.xz, g.m_Middle.a.xz); right *= (1f - part.kind.m_SyncVertexOffsetsRight.w) * math.distance(g.m_Middle.a.xz, g.m_Left.m_Right.a.xz);
            a.m_Right = g.m_Middle; part.Add(a, true, LaneFlags.MiddleRight); a.m_Left = g.m_Middle; a.m_Right = g.m_Left.m_Right; part.Add(a, true, LaneFlags.MiddleLeft);
            float3 d = g.m_Middle.d; var middle = new Bezier4x3(d, d, d, d); b = g.m_Right; b.m_Right = middle; if (left != 0f) Closer(ref b.m_Left, d, left); far.Add(b, false, LaneFlags.MiddleRight);
            b.m_Left = middle; b.m_Right = g.m_Right.m_Right; if (right != 0f) Closer(ref b.m_Right, d, right); far.Add(b, false, LaneFlags.MiddleLeft);
        }

        /// <summary>A wall that ends here goes on as plain ground.</summary>
        private static bool Lower(ref Flags.Side side)
        {
            if ((side & Flags.Side.LowTransition) == 0) return false; foreach (var wall in s_Walls) if ((side & wall) != 0) { side &= ~(wall | Flags.Side.LowTransition); return true; }
            return false;
        }
        private static readonly Flags.Side[] s_Walls = { Flags.Side.Raised, Flags.Side.Lowered, Flags.Side.SoundBarrier };

        private static void Closer(ref Bezier4x3 c, float3 to, float by) { c.a = Closer(c.a, to, by); c.b = Closer(c.b, to, by); c.c = Closer(c.c, to, by); c.d = Closer(c.d, to, by); }
        private static float3 Closer(float3 p, float3 to, float by) { float3 way = to - p; return p + MathUtils.Normalize(way, way.xz) * by; }

        private struct Part
        {
            public List<LaneSection> to; public NetGeometryData shape; public NetCompositionData kind; public TerrainComposition more; public float beside; public LaneFlags flags;

            /// <summary>near: the half at the beginning of the road or away from the node. The three heights are those at the left border, in the middle and at the right border.</summary>
            public void Add(NetPart s, bool near, LaneFlags half = 0)
            {
                var on = flags | half; Flags.Side l = kind.m_Flags.m_Left, r = kind.m_Flags.m_Right; if (((l | r) & Flags.Side.Raised) != 0) on |= LaneFlags.Raised; float wide = kind.m_Width; const Flags.Side turns = Flags.Side.LowTransition | Flags.Side.HighTransition;
                if (math.any(more.m_WidthOffset != 0f))
                {
                    var was = s; float4 per = 1f / math.max(0.001f, new float4(math.distance(s.m_Left.a.xz, s.m_Right.a.xz), math.distance(s.m_Left.b.xz, s.m_Right.b.xz), math.distance(s.m_Left.c.xz, s.m_Right.c.xz), math.distance(s.m_Left.d.xz, s.m_Right.d.xz)));
                    if (more.m_WidthOffset.x != 0f && (half & LaneFlags.MiddleLeft) == 0) { s.m_Left = MathUtils.Lerp(was.m_Left, was.m_Right, new Bezier4x1 { abcd = more.m_WidthOffset.x * per }); wide -= more.m_WidthOffset.x; }
                    if (more.m_WidthOffset.y != 0f && (half & LaneFlags.MiddleRight) == 0) { s.m_Right = MathUtils.Lerp(was.m_Right, was.m_Left, new Bezier4x1 { abcd = more.m_WidthOffset.y * per }); wide -= more.m_WidthOffset.y; }
                }
                float3 top = near ? new float3(kind.m_EdgeHeights.x, kind.m_SurfaceHeight.min, kind.m_EdgeHeights.y) : new float3(kind.m_EdgeHeights.z, kind.m_SurfaceHeight.min, kind.m_EdgeHeights.w); float2 cut = new float2(math.cmin(top), math.cmax(top)) + more.m_ClipHeightOffset;
                // The land comes down to most, and up to least.
                float3 most = top + more.m_MinHeightOffset, least = top + more.m_MaxHeightOffset; float deep = shape.m_ElevationLimit * 3f; float3 last = kNone; bool mouth = false; var range = kind.m_HeightRange;
                if ((kind.m_State & CompositionState.HasSurface) == 0) { if (Tunnel(kind)) { most = kNone; least = range.max + 1f + more.m_MaxHeightOffset; } else { most = range.min + more.m_MinHeightOffset; least = -kNone; } }
                else if (Elevated(kind) || (shape.m_MergeLayers & Layer.Waterway) != 0) { if (((l | r) & turns) == 0) most = range.min; least = -kNone; }
                else if (Tunnel(kind))
                {
                    if ((l & Flags.Side.HighTransition) != 0) last.xy = math.min(last.xy, most.xy); if ((r & Flags.Side.HighTransition) != 0) last.yz = math.min(last.yz, most.yz);
                    if (((l | r) & turns) == 0) { most = kNone; least = range.max + 1f; } else { mouth = true; most = math.max(most, deep); cut.y = math.max(cut.y, deep); }
                }
                else
                {
                    if ((l & Flags.Side.Lowered) != 0) { if ((l & Flags.Side.LowTransition) != 0) last.xy = math.min(last.xy, most.xy); most.xy = math.max(most.xy, deep); cut.y = math.max(cut.y, deep); } else if ((l & Flags.Side.Raised) != 0) least.xy = -kNone;
                    if ((r & Flags.Side.Lowered) != 0) { if ((r & Flags.Side.LowTransition) != 0) last.yz = math.min(last.yz, most.yz); most.yz = math.max(most.yz, deep); cut.y = math.max(cut.y, deep); } else if ((r & Flags.Side.Raised) != 0) least.yz = -kNone;
                }
                float middle = math.saturate(1f - math.max(wide * 0.2f, 3f) / math.max(1f, wide)); Put(s, most, least, cut, middle, on); if ((on & LaneFlags.ShiftTerrain) == 0) return; on &= ~LaneFlags.ClipTerrain;
                if (math.any(last != kNone)) { Bounds1 t = new Bounds1(0f, 1f), u = t; MathUtils.ClampLengthInverse(s.m_Left.xz, ref t, 3f); MathUtils.ClampLengthInverse(s.m_Right.xz, ref u, 3f); var end = s; end.m_Left = MathUtils.Cut(s.m_Left, t); end.m_Right = MathUtils.Cut(s.m_Right, u); Put(end, last, least, cut, middle, on); }
                if (mouth) { var front = s; front.m_Left = Front(s.m_Left); front.m_Right = Front(s.m_Right); Put(front, deep, range.max + 1f, cut, middle, on); }
            }

            /// <summary>Two metres either way, straight on.</summary>
            private static Bezier4x3 Front(Bezier4x3 c) { float3 way = MathUtils.StartTangent(c); way = MathUtils.Normalize(way, way.xz) * 2f; return NetUtils.StraightCurve(c.a + way, c.a - way); }

            private void Put(NetPart s, float3 most, float3 least, float2 cut, float middle, LaneFlags on)
            {
                var b = (MathUtils.Bounds(s.m_Left) | MathUtils.Bounds(s.m_Right)).xz; b.min -= beside; b.max += beside;
                to.Add(new LaneSection { m_Bounds = b, m_Left = Four(s.m_Left), m_Right = Four(s.m_Right), m_MinOffset = most, m_MaxOffset = least, m_ClipOffset = cut, m_WidthOffset = beside, m_MiddleSize = middle, m_Flags = on });
            }
        }

        /// <summary>The four points of a border, one in each row, as the game keeps them for its shaders.</summary>
        private static float4x3 Four(Bezier4x3 c) => new float4x3(new float4(c.a.x, c.b.x, c.c.x, c.d.x), new float4(c.a.y, c.b.y, c.c.y, c.d.y), new float4(c.a.z, c.b.z, c.c.z, c.d.z));

        /// <summary>A border again as a curve.</summary>
        public static Bezier4x3 Curve(float4x3 m) => new Bezier4x3(new float3(m.c0.x, m.c1.x, m.c2.x), new float3(m.c0.y, m.c1.y, m.c2.y), new float3(m.c0.z, m.c1.z, m.c2.z), new float3(m.c0.w, m.c1.w, m.c2.w));
    }
}
