using System;
using System.Linq;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Tools;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RampSolver;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Instachange
{
    /// <summary>The tool behind the tile that cleans up. It shows which ramps and junctions belong to the interchange under the pointer, and a click asks whether to clean them up.</summary>
    public partial class CleanTool : ToolBaseSystem
    {
        private InterchangePrefab m_Prefab;
        private OverlayRenderSystem m_Overlay;
        private CleanSystem m_Cleaner;
        private InterchangeTool m_Builder;
        private Entity m_Road;
        private Existing m_Found;

        public override string toolID => "Instachange Clean-up Tool";
        public override PrefabBase GetPrefab() => m_Prefab;
        public override bool TrySetPrefab(PrefabBase prefab)
        {
            if (!(prefab is InterchangePrefab p) || p.tile != Catalog.Clean) return false; if (p == m_Prefab) return true; m_Prefab = p; m_ToolSystem.EventPrefabChanged?.Invoke(p); return true;
        }

        protected override void OnCreate()
        {
            base.OnCreate(); m_Overlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>(); m_Cleaner = World.GetOrCreateSystemManaged<CleanSystem>(); m_Builder = World.GetOrCreateSystemManaged<InterchangeTool>();
        }

        protected override void OnStartRunning() { base.OnStartRunning(); applyAction.shouldBeEnabled = true; m_Road = Entity.Null; m_Found = null; m_Cleaner.Forget(); }
        protected override void OnStopRunning() { m_Road = Entity.Null; m_Found = null; base.OnStopRunning(); }

        public override void InitializeRaycast()
        {
            base.InitializeRaycast(); m_ToolRaycastSystem.typeMask = TypeMask.Net; m_ToolRaycastSystem.netLayerMask = Layer.Road; m_ToolRaycastSystem.raycastFlags |= RaycastFlags.SubElements;
        }

        // ---- what the panel shows and sets ----

        internal bool Active => m_ToolSystem.activeTool == this;
        internal bool OnPanel => (m_ToolRaycastSystem.raycastFlags & RaycastFlags.UIDisable) != 0;

        /// <summary>What stands beside the pointer, as the name of a text.</summary>
        internal string Says(out int n)
        {
            n = m_Found?.junctions.Count ?? 0; string stage = Stage(); return stage ?? (m_Found != null ? "CLEAN_READY" : m_Road != Entity.Null ? "CLEAN_NOTHING" : "CLEAN_POINT");
        }

        private string Stage()
        {
            switch (m_Cleaner.Now) { case CleanSystem.Stage.Looking: return "CLEAN_LOOKING"; case CleanSystem.Stage.Asking: return "CLEAN_ASKING"; case CleanSystem.Stage.Saving: return "CLEAN_SAVING"; case CleanSystem.Stage.Working: return "CLEAN_WORKING"; default: return null; }
        }

        internal string State() => new JObject
        {
            ["clean"] = new JObject { ["stage"] = Stage(), ["percent"] = m_Cleaner.Now == CleanSystem.Stage.Working ? m_Cleaner.Percent : 0, ["result"] = m_Cleaner.Result, ["cleaned"] = m_Cleaner.Cleaned, ["kept"] = m_Cleaner.Kept, ["missed"] = m_Cleaner.Missed, ["tidy"] = m_Builder.choice.tidy, ["realistic"] = m_Builder.choice.realistic }
        }.ToString(Formatting.None);

        internal void Set(string name, double v)
        {
            switch (name) { case "tidy": m_Builder.choice.tidy = v > 0.5; m_Cleaner.Forget(); return; case "realistic": m_Builder.choice.realistic = v > 0.5; m_Cleaner.Forget(); return; case "city": m_Cleaner.Begin(null, m_Builder.choice.tidy, m_Builder.choice.realistic); return; }
        }

        // ---- each frame ----

        protected override JobHandle OnUpdate(JobHandle deps)
        {
            applyMode = ApplyMode.None; if (!MainThreadSystem.InCity || m_Prefab == null) return deps;
            try { Step(); } catch (Exception e) { Mod.log.Error(e, "clean-up tool"); m_ToolSystem.activeTool = m_DefaultToolSystem; }
            return deps;
        }

        private void Step()
        {
            if (m_Cleaner.Now != CleanSystem.Stage.Idle) { if (m_Cleaner.Now != CleanSystem.Stage.Asking) { m_Found = null; m_Road = Entity.Null; } Paint(); return; }
            var road = !OnPanel && GetRaycastResult(out Entity hit, out RaycastHit _) ? Road(hit) : Entity.Null; if (road != m_Road) { m_Road = road; m_Found = Look(); }
            if (m_Found != null && applyAction.WasPressedThisFrame() && m_Builder.Counts("map")) { m_Found = Look(); if (m_Found != null) m_Cleaner.Begin(m_Found, m_Builder.choice.tidy, m_Builder.choice.realistic); } // looked at once more, because the city may have changed since
            Paint();
        }

        private Existing Look() => m_Road == Entity.Null ? null : Existing.At(new Streets(new City(MainThreadSystem.Instance)), new Id(m_Road.Index, m_Road.Version));

        /// <summary>The road under the pointer. At a junction it is one with one direction, because that may be a ramp.</summary>
        private Entity Road(Entity e)
        {
            if (EntityManager.HasComponent<Game.Net.Edge>(e)) return e; if (!EntityManager.HasComponent<Game.Net.Node>(e)) return Entity.Null; var city = new City(MainThreadSystem.Instance);
            var s = city.Node(new Id(e.Index, e.Version)).ends.Select(city.Segment).Where(x => x != null && x.type.road).OrderBy(x => x.type.oneway ? x.type.lanes : 100).FirstOrDefault(); return s == null ? Entity.Null : Definitions.To(s.id);
        }

        private static readonly Color s_Ramp = new Color(0.55f, 0.85f, 1f, 0.75f), s_Junction = new Color(1f, 0.75f, 0.25f, 1f);

        private void Paint()
        {
            if (m_Found == null) return; var b = m_Overlay.GetBuffer(out var before); before.Complete();
            foreach (int i in m_Found.ramps) b.DrawCurve(s_Ramp, Definitions.To(m_Found.plan.roads[i].curve, p => p), 5f);
            foreach (var m in m_Found.rules.meetings) b.DrawCircle(s_Junction, new Color(0f, 0f, 0f, 0f), 1.5f, 0, new float2(0f, 1f), Definitions.To(m_Found.plan.nodes[m.node].at), 20f);
        }
    }
}
