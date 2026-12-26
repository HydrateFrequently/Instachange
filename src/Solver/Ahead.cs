using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace RampSolver
{
    /// <summary>
    /// Works out the tries of a search on several processors, and still gives the result that one after the other gives. Where the next tries look depends on
    /// what the ones before found, but most of them find nothing better. So the next few are worked out as if that were so; where it was not, their answers
    /// are thrown away and asked for again.
    /// </summary>
    internal sealed class Ahead<T> : IDisposable
    {
        private sealed class Job { public int n; public double[] at; public int flips; public bool taken, done; public T result; }

        private readonly Func<double[], int, T> m_Look;
        private readonly List<Job> m_Jobs = new List<Job>();
        private bool m_Over;

        /// <summary>look: one try, for its sizes and whether it also looks at who passes over whom. It is called on several threads at once and must not throw.</summary>
        public Ahead(Func<double[], int, T> look) { m_Look = look; Interlocked.Increment(ref Processors.working); }

        /// <summary>So many tries are worked out in advance.</summary>
        public static int Far => Processors.most < 2 ? 0 : 2 * Processors.most;

        /// <summary>The result of try n. next: the tries after it as they will be when this one changes nothing.</summary>
        public T Get(int n, double[] at, int flips, IEnumerable<KeyValuePair<double[], int>> next)
        {
            Job mine; bool own;
            lock (m_Jobs)
            {
                mine = Take(n, at, flips); m_Jobs.RemoveAll(j => j.n <= n); int k = n + 1; foreach (var x in next) { var j = Take(k++, x.Key, x.Value); m_Jobs.RemoveAll(o => o.n == j.n); m_Jobs.Add(j); }
                m_Jobs.RemoveAll(j => j.n >= k); own = !mine.taken; mine.taken = true;
                for (int free = m_Jobs.Count(j => !j.taken); free > 0 && Processors.Enter(); free--) Task.Run((Action)Help);
            }
            if (own) return m_Look(at, flips);
            // Another thread is at it. Until it is done this one takes a later try.
            while (true)
            {
                Job other; lock (m_Jobs) { if (mine.done) return mine.result; other = Free(); if (other == null) { Monitor.Wait(m_Jobs); continue; } }
                Do(other);
            }
        }

        /// <summary>The job for a try that is there already, when it was asked the same, or a new one.</summary>
        private Job Take(int n, double[] at, int flips) => m_Jobs.FirstOrDefault(j => j.n == n && j.flips == flips && j.at.SequenceEqual(at)) ?? new Job { n = n, at = at, flips = flips };

        /// <summary>Takes the next try that nobody is at, or null.</summary>
        private Job Free() { Job r = null; foreach (var j in m_Jobs) if (!j.taken && (r == null || j.n < r.n)) r = j; if (r != null) r.taken = true; return r; }
        private void Do(Job job) { var r = m_Look(job.at, job.flips); lock (m_Jobs) { job.result = r; job.done = true; Monitor.PulseAll(m_Jobs); } }

        private void Help()
        {
            try
            {
                while (true)
                {
                    Job job; lock (m_Jobs) job = m_Over ? null : Free(); if (job == null) return; Do(job);
                }
            }
            finally { Interlocked.Decrement(ref Processors.working); }
        }

        public void Dispose() { lock (m_Jobs) { m_Over = true; m_Jobs.Clear(); } Interlocked.Decrement(ref Processors.working); }
    }

    /// <summary>How many processors all searches together take. The game needs the others.</summary>
    internal static class Processors
    {
        internal static int most = Math.Max(1, Environment.ProcessorCount / 2), working;
        internal static bool Enter() { if (Interlocked.Increment(ref working) <= most) return true; Interlocked.Decrement(ref working); return false; }
    }

    /// <summary>Random numbers that can be read again from any place, so that a search can look ahead. It gives the same ones as Random itself.</summary>
    internal sealed class Tape
    {
        private readonly Random m_Random;
        private readonly List<double> m_Read = new List<double>();
        public Tape(int seed) { m_Random = new Random(seed); }
        public double Next(ref int place) { while (m_Read.Count <= place) m_Read.Add(m_Random.NextDouble()); return m_Read[place++]; }
        public int Next(ref int place, int most) => (int)(Next(ref place) * most);
    }
}
