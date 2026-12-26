using System.Collections.Generic;

namespace Instachange
{
    /// <summary>How far lanes are moved to the side, so that a ramp leaves and joins in a soft curve.</summary>
    internal static class Easing
    {
        /// <summary>For each lane that moves, how many metres to the right each of its places goes. Lanes that stay are not in it.</summary>
        public static Dictionary<LanePiece, double[]> Of(IList<LanePiece> lanes, bool left) => new Dictionary<LanePiece, double[]>();
    }
}
