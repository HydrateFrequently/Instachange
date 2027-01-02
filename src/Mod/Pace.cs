using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Instachange
{
    /// <summary>What a frame costs while the builder is open: the whole frame, and what this mod takes of it on the main thread. One line in the log each time the builder is put away, so that a slow city can be told from a slow mod.</summary>
    internal static class Pace
    {
        internal enum Part { Builder, Hiding, Land, Trees, Panel, Texts }
        private const int kParts = 6;
        /// <summary>Fewer frames than these say nothing.</summary>
        private const int kLeast = 30;

        /// <summary>What the builder does one after the other has names of its own (Lap). So many at most, and only what takes this long shows in the log, on average or once, in milliseconds.</summary>
        private const int kLaps = 32; private const double kShown = 0.05, kLong = 5;
        private static readonly string[] s_Lap = new string[kLaps]; private static readonly double[] s_LapNow = new double[kLaps]; private static int s_Laps, s_Swept; private static long s_At;

        private sealed class Sum { public readonly double[] laps = new double[kLaps], lapsWorst = new double[kLaps]; public int swept; public int frames; public double all, worst; public readonly double[] parts = new double[kParts], worsts = new double[kParts]; }
        private static readonly string[] s_Names = { "follows the mouse", "placed", "placed, camera moves", "pulled" };
        private static readonly Dictionary<int, Sum> s_Sums = new Dictionary<int, Sum>();
        private static readonly double[] s_Now = new double[kParts];
        private static int s_As = -1, s_Trees; private static double s_Behind; private static Vector3 s_Eye, s_Way;

        internal static void Add(Part part, Stopwatch since) => s_Now[(int)part] += since.Elapsed.TotalMilliseconds;
        internal static void Trees(int count, double behind) { s_Trees = Math.Max(s_Trees, count); s_Behind = Math.Max(s_Behind, behind); }

        /// <summary>The builder begins its work of this frame, and each Lap says what it did since the last one.</summary>
        internal static void Begin() => s_At = Stopwatch.GetTimestamp();
        internal static void Lap(string name)
        {
            long now = Stopwatch.GetTimestamp(); int i = 0; while (i < s_Laps && !ReferenceEquals(s_Lap[i], name) && s_Lap[i] != name) i++; if (i == kLaps) return; if (i == s_Laps) s_Lap[s_Laps++] = name; s_LapNow[i] += (now - s_At) * 1000.0 / Stopwatch.Frequency; s_At = now;
        }

        /// <summary>Once in each frame. What was added since the last time belongs to the frame that is over.</summary>
        internal static void Frame(bool mine, bool placed, bool pulled)
        {
            if (s_As >= 0) { if (!s_Sums.TryGetValue(s_As, out var s)) s_Sums[s_As] = s = new Sum(); double took = Time.unscaledDeltaTime * 1000; s.frames++; s.all += took; s.worst = Math.Max(s.worst, took); for (int i = 0; i < kParts; i++) { s.parts[i] += s_Now[i]; s.worsts[i] = Math.Max(s.worsts[i], s_Now[i]); } for (int i = 0; i < s_Laps; i++) { s.laps[i] += s_LapNow[i]; s.lapsWorst[i] = Math.Max(s.lapsWorst[i], s_LapNow[i]); } s.swept += GC.CollectionCount(0) - s_Swept; }
            Array.Clear(s_Now, 0, kParts); Array.Clear(s_LapNow, 0, kLaps); s_Swept = GC.CollectionCount(0); if (!mine) { if (s_As >= 0) Tell(); s_As = -1; return; }
            var eye = Camera.main; bool moves = false; if (eye != null) { var t = eye.transform; moves = (t.position - s_Eye).sqrMagnitude > 0.01f || (t.forward - s_Way).sqrMagnitude > 1e-7f; s_Eye = t.position; s_Way = t.forward; } s_As = pulled ? 3 : !placed ? 0 : moves ? 2 : 1;
        }

        private static string Laps(Sum s, Func<double, string> n)
        {
            var most = Enumerable.Range(0, s_Laps).Where(i => s.laps[i] / s.frames >= kShown || s.lapsWorst[i] >= kLong).OrderByDescending(i => s.laps[i]).Select(i => $"{s_Lap[i]} {(s.laps[i] / s.frames).ToString("0.00", CultureInfo.InvariantCulture)}, {n(s.lapsWorst[i])}").ToList(); return most.Count == 0 ? "" : "; of the builder: " + string.Join(", ", most);
        }

        private static void Tell()
        {
            var said = s_Sums.Where(x => x.Value.frames >= kLeast).OrderBy(x => x.Key).Select(x => { var s = x.Value; string n(double v) => v.ToString("0.0", CultureInfo.InvariantCulture); return $"{s_Names[x.Key]} {s.frames} frames of {n(s.all / s.frames)} ms, longest {n(s.worst)} ({string.Join(", ", Enumerable.Range(0, kParts).Select(i => $"{((Part)i).ToString().ToLowerInvariant()} {n(s.parts[i] / s.frames)}, {n(s.worsts[i])}"))}; memory tidied {s.swept} times{Laps(s, n)})"; }).ToList();
            if (said.Count > 0) Mod.log.Info("Frames: " + string.Join("; ", said) + FormattableString.Invariant($"; up to {s_Trees} trees hidden, at most {s_Behind:0.0} ms in the background")); s_Sums.Clear(); s_Trees = 0; s_Behind = 0;
        }
    }
}
