using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Game;
using Game.SceneFlow;

namespace Instachange
{
    /// <summary>Reads the city on the game's main thread, whichever thread asks.</summary>
    internal sealed class MainThread : IGame
    {
        private static readonly ConcurrentQueue<Action> s_Queue = new ConcurrentQueue<Action>();
        private static int s_Count;

        public Task<T> Read<T>(Func<ICity, T> f)
        {
            // Continuations must not run on the main thread: a search would then hold up the game.
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            s_Queue.Enqueue(() =>
            {
                try
                {
                    var system = MainThreadSystem.Instance;
                    if (system == null || !MainThreadSystem.InCity) throw new Refusal("no_city", "No city is loaded.");
                    done.TrySetResult(f(new City(system)));
                }
                catch (Exception e) { done.TrySetException(e); }
            });
            Interlocked.Increment(ref s_Count);
            return done.Task;
        }

        internal static bool Any => Volatile.Read(ref s_Count) != 0;

        /// <summary>Runs what waits until the milliseconds are used up. The rest waits for the next frame.</summary>
        internal static void Step(double budget)
        {
            var watch = Stopwatch.StartNew();
            while (s_Queue.TryDequeue(out var job))
            {
                Interlocked.Decrement(ref s_Count); job();
                if (budget > 0 && watch.Elapsed.TotalMilliseconds >= budget) break;
            }
        }
    }

    /// <summary>With nothing to do it costs one integer check per frame.</summary>
    public partial class MainThreadSystem : GameSystemBase
    {
        internal static MainThreadSystem Instance { get; private set; }

        /// <summary>Goes up with each city that is loaded: ids from before mean nothing then.</summary>
        internal static int Number { get; private set; }

        internal static bool InCity { get { var gm = GameManager.instance; return gm != null && gm.gameMode.IsGame() && !gm.isGameLoading; } }

        protected override void OnCreate() { base.OnCreate(); Instance = this; }

        protected override void OnDestroy()
        {
            Instance = null; MainThread.Step(0); // what still waits is told that there is no city
            base.OnDestroy();
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode) { base.OnGamePreload(purpose, mode); Number++; }

        protected override void OnUpdate() { if (MainThread.Any) MainThread.Step(2); }
    }
}
