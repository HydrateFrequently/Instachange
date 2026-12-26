using System.Collections.Generic;

namespace Instachange
{
    /// <summary>What a street has where it crosses or joins others: stop lines, give way lines, lines that lead through a junction.</summary>
    internal static class StreetPaint
    {
        public static List<Stroke> Paint(IList<LanePiece> lanes, Region region, bool left) => new List<Stroke>();
    }
}
