using System;
using Game.Simulation;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Instachange
{
    /// <summary>The land's own heights, without what roads and buildings press into it: the map that the terrain tool changes (TerrainSystem.heightmap). It lies on the graphics card, so a copy is fetched while the tool is active, and anew when this mod has changed it.</summary>
    internal static class Natural
    {
        private static NativeArray<ushort> s_Land;
        private static AsyncGPUReadbackRequest s_Asked;
        private static bool s_Asking, s_Ready, s_Told;
        private static int s_Changes = -1, s_AskedChanges;
        private static int2 s_Size;

        /// <summary>Another number for each copy, and 0 as long as there is none.</summary>
        public static int Number => s_Ready ? s_Number : 0;
        private static int s_Number;

        /// <summary>Every frame while the tool is active.</summary>
        public static void Update(TerrainSystem terrain)
        {
            if (s_Asking)
            {
                if (!s_Asked.done) return; s_Asking = false; if (!s_Asked.hasError) { s_Ready = true; s_Number++; s_Changes = s_AskedChanges; } else { s_Changes = s_AskedChanges; if (!s_Told) { s_Told = true; Mod.log.Warn("Land: its own heights can't be read, so the preview keeps what old roads did to it"); } }
            }
            if (s_Changes == Digging.Changes) return; if (!(terrain.heightmap is RenderTexture map) || map.graphicsFormat != GraphicsFormat.R16_UNorm) { s_Changes = Digging.Changes; return; }
            s_Size = new int2(map.width, map.height); if (!s_Land.IsCreated || s_Land.Length != map.width * map.height) { if (s_Land.IsCreated) s_Land.Dispose(); s_Ready = false; s_Land = new NativeArray<ushort>(map.width * map.height, Allocator.Persistent, NativeArrayOptions.UninitializedMemory); }
            s_Ready = false; s_AskedChanges = Digging.Changes; s_Asked = AsyncGPUReadback.RequestIntoNativeArray(ref s_Land, map); s_Asking = true;
        }

        /// <summary>A piece of it, row by row, or null when it isn't there.</summary>
        public static ushort[] Piece(int2 a, int2 n, int2 size)
        {
            if (!s_Ready || math.any(size != s_Size)) return null; var r = new ushort[n.x * n.y]; for (int z = 0; z < n.y; z++) NativeArray<ushort>.Copy(s_Land, a.x + (a.y + z) * size.x, r, z * n.x, n.x); return r;
        }

        /// <summary>When the tool is put away: the land can change in the meantime.</summary>
        public static void Forget()
        {
            if (s_Asking) { s_Asked.WaitForCompletion(); s_Asking = false; } s_Ready = false; s_Changes = -1; if (s_Land.IsCreated) s_Land.Dispose();
        }
    }
}
