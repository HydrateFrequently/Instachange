using System;
using System.Collections.Generic;
using V = RampSolver.V;

namespace Instachange
{
    /// <summary>
    /// The land inside a line, in squares: which of them something is to be done with when the line moves, so that a small move costs little however much stands inside. Without anything of the game, for tests/Stage/Clears.cs.
    /// </summary>
    internal sealed class Cells
    {
        internal const double kCell = 32;
        /// <summary>Outside, wholly inside, or on the line: there each thing has to be looked at.</summary>
        internal const byte kOut = 0, kIn = 1, kEdge = 2;
        private static readonly byte[] s_Turns = { kIn, kEdge, kOut };
        internal struct Cell { public int x, z; public byte how; }

        private readonly Dictionary<long, byte> m_Is = new Dictionary<long, byte>(), m_Want = new Dictionary<long, byte>();
        private readonly HashSet<long> m_Open = new HashSet<long>();
        private readonly List<long> m_Some = new List<long>();
        private V[] m_Line = new V[0];

        internal V[] Line => m_Line;
        internal int Open => m_Open.Count;
        /// <summary>Nothing is inside, and everything outside has been dealt with.</summary>
        internal bool Empty => m_Open.Count == 0 && m_Is.Count == 0;

        internal static int Of(double x) => (int)Math.Floor(x / kCell);
        private static long Key(int x, int z) => (long)x << 32 | (uint)z;

        /// <summary>The line has moved, or is gone with null. False when it is where it was.</summary>
        internal bool Move(V[] line)
        {
            line = line == null || line.Length < 3 ? new V[0] : line; if (Same(line)) return false; m_Line = line; m_Want.Clear();
            for (int i = 0; i < line.Length; i++)
            {
                V a = line[i], b = line[(i + 1) % line.Length]; int n = Math.Max(1, (int)Math.Ceiling((b - a).Length / 2)); for (int k = 0; k <= n; k++) { V v = a + (b - a) * (k / (double)n); m_Want[Key(Of(v.x), Of(v.z))] = kEdge; }
            }
            if (line.Length > 0)
            {
                double low = double.MaxValue, high = double.MinValue; foreach (var v in line) { low = Math.Min(low, v.z); high = Math.Max(high, v.z); } var cuts = new List<double>();
                for (int z = Of(low); z <= Of(high); z++)
                {
                    double at = (z + 0.5) * kCell; cuts.Clear(); for (int i = 0; i < line.Length; i++) { V a = line[i], b = line[(i + 1) % line.Length]; if (a.z > at != b.z > at) cuts.Add(a.x + (b.x - a.x) * (at - a.z) / (b.z - a.z)); } cuts.Sort();
                    for (int i = 0; i + 1 < cuts.Count; i += 2) for (int x = Of(cuts[i]); x <= Of(cuts[i + 1]); x++) { double c = (x + 0.5) * kCell; long key = Key(x, z); if (c > cuts[i] && c < cuts[i + 1] && !m_Want.ContainsKey(key)) m_Want[key] = kIn; }
                }
            }
            m_Open.Clear(); foreach (var w in m_Want) if (w.Value == kEdge || !m_Is.TryGetValue(w.Key, out byte now) || now != w.Value) m_Open.Add(w.Key); foreach (var i in m_Is) if (!m_Want.ContainsKey(i.Key)) m_Open.Add(i.Key);
            return true;
        }

        /// <summary>It lies where it was, about.</summary>
        internal bool Same(V[] line)
        {
            if (line == null) return m_Line.Length == 0; if (line.Length != m_Line.Length) return false; for (int i = 0; i < line.Length; i++) if ((line[i] - m_Line[i]).Length > 0.5) return false; return true;
        }

        /// <summary>Something new stands there.</summary>
        internal void Again(V at) { long key = Key(Of(at.x), Of(at.z)); if (!m_Is.ContainsKey(key) && !m_Want.ContainsKey(key)) return; m_Is[key] = kEdge; m_Open.Add(key); }

        /// <summary>The next squares to deal with: first those that are wholly inside, so that a line that moves on and on doesn't outrun them, and last what comes back. Until Done says so they count as begun, whatever the line does meanwhile.</summary>
        internal void Next(List<Cell> into, int most)
        {
            into.Clear(); m_Some.Clear(); foreach (byte turn in s_Turns) foreach (long key in m_Open) { if (into.Count >= most) break; if (!m_Want.TryGetValue(key, out byte how)) how = kOut; if (how != turn) continue; into.Add(new Cell { x = (int)(key >> 32), z = (int)key, how = how }); m_Some.Add(key); }
            foreach (long key in m_Some) m_Is[key] = kEdge;
        }

        /// <summary>So many of the last Next are dealt with, from the first on. Before the line moves again.</summary>
        internal void Done(List<Cell> cells, int count)
        {
            for (int i = 0; i < count; i++) { long key = Key(cells[i].x, cells[i].z); m_Open.Remove(key); if (cells[i].how == kOut) m_Is.Remove(key); else m_Is[key] = cells[i].how; }
        }

        internal void Clear() { m_Is.Clear(); m_Want.Clear(); m_Open.Clear(); m_Line = new V[0]; }

        internal static bool Inside(V[] line, V v)
        {
            bool inside = false; for (int i = 0, j = line.Length - 1; i < line.Length; j = i++) if (line[i].z > v.z != line[j].z > v.z && v.x < (line[j].x - line[i].x) * (v.z - line[i].z) / (line[j].z - line[i].z) + line[i].x) inside = !inside; return inside;
        }
    }
}
