using System.Threading;

namespace RampSolver
{
    /// <summary>Is told of the tries of a search, for the recordings of a test build (see Tries in src/Test). Nobody listens in a build for players.</summary>
    internal interface IWatch
    {
        /// <summary>A search for the sizes of one type begins. One question can need several: with steeper slopes, with tight bends, with the directions apart.</summary>
        IPass Begins(Site site, Recipe recipe, Knob[] knobs);
    }

    /// <summary>One such search. Its tries come one after the other on one thread.</summary>
    internal interface IPass
    {
        /// <summary>at: the sizes of a try. why: what stopped it, or null when it fits. kind: the same without its numbers. best: it is better than all before.</summary>
        void Tried(double[] at, string why, string kind, Plan plan, bool best);
        void Ends(Answer answer);
        /// <summary>Only a replay ever says so: it stops after as many tries as the computer managed when it was recorded, whatever the clock says.</summary>
        bool Enough { get; }
    }

    internal static class Watch
    {
        /// <summary>Who listens to the question that is worked on here. It goes along to the threads that the question starts.</summary>
        internal static readonly AsyncLocal<IWatch> now = new AsyncLocal<IWatch>();
    }
}
