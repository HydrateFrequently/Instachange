using System;
using System.Collections.Generic;
using System.Linq;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using SecondaryLane = Game.Prefabs.SecondaryLane;

namespace Instachange
{
    /// <summary>
    /// The lines to paint with: the game's own, and those that LineTypesSystem adds in the widths that roads need. What each line looks like is read from its picture, because the names are nobody's
    /// promise. Read from the game's code, 1.7; that a stretched line is drawn wider is a guess until the trials have run.
    /// </summary>
    internal sealed class LineTypes : ILineTypes
    {
        /// <summary>A line of the game, or one of ours.</summary>
        internal sealed class Line
        {
            public Entity prefab; public NetLaneGeometryPrefab from; public string name;
            /// <summary>Metres: the paint, how far its middle is to the right of the place it is put at, the mesh with its empty borders, and the length after which the picture begins again.</summary>
            public double wide, aside, mesh, length;
            /// <summary>The game draws no piece shorter than this.</summary>
            public double shortest;
            public int lines; public bool yellow, solid;
            /// <summary>Whether it was seen in its picture. Otherwise colour and gaps are guesses.</summary>
            public bool seen;
            /// <summary>How much wider one of ours is than the line of the game that it is made of: 0 is the same, -0.5 half of it.</summary>
            public float stretch; public bool ours;
        }

        /// <summary>What was found for a line that is wanted.</summary>
        internal struct Match { public Line line; /// <summary>How many metres it is too wide, or too narrow when below 0.</summary>
            public double off; public bool colour; }

        private const string kName = "Instachange line ";
        /// <summary>Metres. Everything between is painted with the nearest.</summary>
        internal static readonly double[] Widths = { 0.10, 0.12, 0.15, 0.20, 0.25, 0.30, 0.35, 0.40, 0.45, 0.50, 0.55, 0.60 };
        /// <summary>The game does not draw a lane that is shorter. Letters and arrows have pieces from about 0.3 m.</summary>
        private const double kLeast = 0.1, kLetter = 0.3;

        private readonly World m_World;
        private readonly Dictionary<Entity, Line> m_Ours = new Dictionary<Entity, Line>();
        private List<Line> m_Game;

        public LineTypes(World world) { m_World = world; }

        private EntityManager Entities => m_World.EntityManager;

        public Entity For(double wide, bool yellow, Rule rule) => Find(wide, yellow, rule).line?.prefab ?? Entity.Null;

        /// <summary>The nearest line without gaps. White when the game has no yellow one: a line in the wrong colour still leads better than none.</summary>
        internal Match Find(double wide, bool yellow, Rule rule)
        {
            bool letter = rule == Rule.Arrow || rule == Rule.Word || rule == Rule.Yield; var all = Known().Concat(m_Ours.Values).Where(l => Usable(l) && (!letter || l.shortest <= kLetter)).ToList(); var right = all.Where(l => l.yellow == yellow).ToList();
            // Of two that fit alike, the game's. Not for wide ones: its line of 0.5 m came out grey and worn in the game, and ours are made of a clean one.
            var best = (right.Count > 0 ? right : all.Where(l => !l.yellow)).OrderBy(l => Math.Round(Math.Abs(l.wide - wide), 2)).ThenBy(l => l.ours == wide < 0.35).ThenBy(l => l.shortest).ThenBy(l => l.name, StringComparer.Ordinal).FirstOrDefault(); if (best == null) return default;
            if (best.ours) Ready(best); return new Match { line = best, off = best.wide - wide, colour = best.yellow == yellow };
        }

        private static bool Usable(Line l) => l.solid && l.lines == 1 && l.wide > 0.02 && Math.Abs(l.aside) < 0.05;

        /// <summary>
        /// Makes a new piece as wide as its line says. It has to be called for every piece, right after it is made. The game widens a lane of a junction by m_WidthOffset as a part of the width of its
        /// kind, and draws its mesh that much wider; of a kind without a width it does not.
        /// </summary>
        public void Fit(Entity piece, Entity prefab)
        {
            if (!m_Ours.TryGetValue(prefab, out var l) || l.stretch == 0) return; Ready(l); var lane = new NodeLane { m_WidthOffset = l.stretch }; if (Entities.HasComponent<NodeLane>(piece)) Entities.SetComponentData(piece, lane); else Entities.AddComponentData(piece, lane);
        }

        /// <summary>Ours count as 1 m wide, so that the offset is the stretch. The game knows no width of lines and leaves 0.</summary>
        private void Ready(Line l) { var d = Entities.GetComponentData<NetLaneData>(l.prefab); if (d.m_Width == 1) return; d.m_Width = 1; Entities.SetComponentData(l.prefab, d); }

        // ---- the game's ----

        /// <summary>The game's lines, read once. Empty until the game has set up its own.</summary>
        internal IReadOnlyList<Line> Known()
        {
            if (m_Game != null) return m_Game; var all = new List<Line>(); var prefabs = m_World.GetOrCreateSystemManaged<PrefabSystem>(); var pictures = new Pictures();
            using (var q = Entities.CreateEntityQuery(ComponentType.ReadOnly<SecondaryLaneData>(), ComponentType.ReadOnly<NetLaneGeometryData>(), ComponentType.ReadOnly<NetLaneArchetypeData>(), ComponentType.Exclude<UtilityLaneData>(), ComponentType.Exclude<Created>(), ComponentType.Exclude<Deleted>()))
            using (var found = q.ToEntityArray(Allocator.Temp))
                foreach (var e in found) if (prefabs.TryGetPrefab<NetLaneGeometryPrefab>(e, out var p) && !p.name.StartsWith(kName, StringComparison.Ordinal)) { var l = Read(e, p, pictures); if (l != null) all.Add(l); }
            if (all.Count == 0) return all; m_Game = all.OrderBy(l => l.name, StringComparer.Ordinal).ToList();
            var white = m_Game.Where(l => Usable(l) && !l.yellow).ToList(); var yellow = m_Game.Where(l => Usable(l) && l.yellow).ToList(); Func<List<Line>, string> tell = x => x.Count == 0 ? "none" : string.Join(", ", x.OrderBy(l => l.wide).Select(l => FormattableString.Invariant($"{l.name} {l.wide:0.00} m")));
            string text = $"Road paint: the game has {m_Game.Count} lines, {m_Game.Count(l => l.seen)} read from their pictures. White without gaps: {tell(white)}. Yellow: {tell(yellow)}."; if (white.Count > 0 && yellow.Count > 0) Mod.log.Info(text); else Mod.log.Warn(text); return m_Game;
        }

        /// <summary>Null when it is not paint: only a decal lies on the road.</summary>
        private Line Read(Entity e, NetLaneGeometryPrefab p, Pictures pictures)
        {
            // Those of the other side of traffic, and what only the editor shows, are no line to paint with; one with several meshes can't be measured.
            var meshes = p.m_Meshes?.Where(m => m?.m_Mesh != null && !m.m_RequireEditor).ToList(); if (meshes == null || meshes.Count != 1 || meshes[0].m_RequireLeftHandTraffic || meshes[0].m_RequireRightHandTraffic || meshes[0].m_RequireLevelCrossing || meshes[0].m_RequireTrackCrossing || meshes[0].m_RequireClear) return null;
            var mesh = meshes[0].m_Mesh; if (!mesh.TryGet<DecalProperties>(out var decal)) return null; var prefabs = m_World.GetOrCreateSystemManaged<PrefabSystem>(); if (!prefabs.TryGetEntity(mesh, out var me) || !Entities.HasComponent<MeshData>(me)) return null; var data = Entities.GetComponentData<MeshData>(me); if ((data.m_State & MeshFlags.Tiling) != 0) return null;
            float3 size = data.m_Bounds.max - data.m_Bounds.min; double length = Math.Max(1, size.z); int parts = data.m_TilingCount;
            // A picture in parts, such as a dash and its gap, is only drawn in whole parts: a piece shorter than half a part gets none.
            var l = new Line { prefab = e, from = p, name = p.name, mesh = size.x, length = length, shortest = parts > 0 ? Math.Max(kLeast, length / parts / 2) : kLeast }; LinePicture seen = null; try { seen = pictures.See(mesh, decal); } catch (Exception x) { Mod.log.Warn($"Road paint: the picture of {p.name} can't be read: {x.Message}"); }
            if (seen != null && seen.lines > 0) { l.seen = true; l.lines = seen.lines; l.wide = seen.wide * size.x; l.aside = seen.aside * size.x; l.solid = seen.Solid && !(parts > 0 && seen.wide == 1 && seen.along == 1); /* a picture that is full everywhere hides its gaps elsewhere */ l.yellow = seen.yellow; }
            else { Func<string, bool> has = w => p.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0; l.lines = has("double") ? 2 : 1; l.wide = size.x; l.solid = parts == 0 && !has("dash"); l.yellow = has("yellow"); }
            return l;
        }

        /// <summary>Looks at the pictures of the game's paint. Many lines share one.</summary>
        private sealed class Pictures
        {
            private const int kColumns = 128, kRows = 512;

            /// <summary>Null when the game keeps no picture that can be read.</summary>
            public LinePicture See(RenderPrefab mesh, DecalProperties decal)
            {
                if (mesh.materialCount == 0) return null; var surface = mesh.GetSurfaceAsset(0); surface.LoadProperties(true); // as the game does before it draws it, so nothing changes for it
                var asset = surface.textures.Where(t => t.Key.IndexOf("BaseColor", StringComparison.OrdinalIgnoreCase) >= 0).Select(t => t.Value).FirstOrDefault(); if (asset == null) return null;
                bool there = asset.isObjectLoaded; var picture = asset.Load() as Texture; if (picture == null) return null; RenderTexture small = null, was = RenderTexture.active; Texture2D read = null;
                try
                {
                    var area = decal.m_TextureArea; small = RenderTexture.GetTemporary(kColumns, kRows, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(picture, small, area.max - area.min, area.min);
                    RenderTexture.active = small; read = new Texture2D(kColumns, kRows, TextureFormat.RGBA32, false); read.ReadPixels(new Rect(0, 0, kColumns, kRows), 0, 0, false); var bytes = new byte[4 * kColumns * kRows]; int i = 0; foreach (var c in read.GetPixels32()) { bytes[i++] = c.r; bytes[i++] = c.g; bytes[i++] = c.b; bytes[i++] = c.a; }
                    var tint = surface.colors.TryGetValue("_BaseColor", out var t) ? t : Color.white; return LinePicture.Of(bytes, kColumns, kRows, tint.r, tint.g, tint.b);
                }
                finally { RenderTexture.active = was; if (small != null) RenderTexture.ReleaseTemporary(small); if (read != null) UnityEngine.Object.Destroy(read); if (!there) asset.Unload(); }
            }
        }

        // ---- ours ----

        /// <summary>
        /// Adds our lines: each is a line of the game with the same mesh and picture, only stretched. They stand in no list of the game, so it never paints with them by itself. The game saves a prefab
        /// only when something in the city is made of it, and our pieces are not there when a city is saved.
        /// </summary>
        public int Add()
        {
            var prefabs = m_World.GetOrCreateSystemManaged<PrefabSystem>(); foreach (bool yellow in new[] { false, true })
            {
                // The one that has to be stretched least, and of those the one that can be the shortest.
                var from = Known().Where(l => Usable(l) && l.yellow == yellow).OrderBy(l => l.shortest > kLetter).ThenBy(l => Math.Abs(Math.Log(l.wide / 0.25))).ThenBy(l => l.name, StringComparer.Ordinal).FirstOrDefault(); if (from == null) continue;
                foreach (double wide in Widths)
                {
                    var p = PrefabBase.Create<NetLaneGeometryPrefab>(FormattableString.Invariant($"{kName}{(yellow ? "yellow" : "white")} {wide * 100:0}")); p.m_Meshes = from.from.m_Meshes; p.AddComponent<SecondaryLane>(); if (!prefabs.AddPrefab(p)) continue; var e = prefabs.GetEntity(p); double by = wide / from.wide;
                    m_Ours[e] = new Line { prefab = e, from = p, name = p.name, wide = wide, aside = from.aside * by, mesh = from.mesh * by, length = from.length, shortest = from.shortest, lines = 1, yellow = yellow, solid = true, seen = from.seen, stretch = (float)by - 1, ours = true };
                }
            }
            return m_Ours.Count;
        }
    }

    /// <summary>Adds our lines once the game has set up its own, right before it sets up new prefabs: see MenuSystem.</summary>
    public partial class LineTypesSystem : GameSystemBase
    {
        internal LineTypes types;

        protected override void OnCreate() { base.OnCreate(); types = new LineTypes(World); }

        protected override void OnUpdate()
        {
            try { if (types.Known().Count == 0) return; Enabled = false; int n = types.Add(); Mod.log.Info($"Road paint: {n} lines added"); }
            catch (Exception e) { Enabled = false; Mod.log.Error(e, "road paint, lines"); }
        }
    }
}
