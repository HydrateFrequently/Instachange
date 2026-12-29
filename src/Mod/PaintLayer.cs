using System.Collections.Generic;
using Colossal.Mathematics;
using Unity.Entities;
using Unity.Mathematics;

namespace Instachange
{
    /// <summary>A piece of paint as the game takes it: a line type of the game, along a curve.</summary>
    internal struct Piece { public Entity prefab; public Bezier4x3 curve; }

    /// <summary>What one road or junction gets.</summary>
    internal sealed class RoadLook
    {
        public readonly List<Piece> pieces = new List<Piece>();
        /// <summary>The game's own lines on it are not drawn.</summary>
        public bool hide;
        /// <summary>Nor are its arrows. They stay where the paint has none of its own instead.</summary>
        public bool arrows = true;
        /// <summary>Where our arrows and words lie. The game's speed numbers are not drawn there.</summary>
        public readonly List<float3> signs = new List<float3>();
        /// <summary>Lanes that lie elsewhere than the game puts them: from where, and to where. By place, because the game can make other lanes of a junction each time it makes the junction anew.</summary>
        public readonly List<KeyValuePair<Bezier4x3, Bezier4x3>> lanes = new List<KeyValuePair<Bezier4x3, Bezier4x3>>();
    }

    /// <summary>
    /// The one part that puts paint into the game, hides the game's own, moves lanes, and keeps all that out of saved cities. How it does so is what the trials in the game decide
    /// (docs/testing.md, group "paint"), so everything else only knows this.
    /// </summary>
    internal interface IPaintLayer
    {
        /// <summary>From now on this road looks so, also after the game makes it anew. The same look again costs nothing.</summary>
        void Set(Entity road, RoadLook look);
        /// <summary>This road is the game's again.</summary>
        void Clear(Entity road);
        void ClearAll();
    }

    /// <summary>Which line type of the game paints a line of this width and colour. Entity.Null when there is none.</summary>
    internal interface ILineTypes { Entity For(double wide, bool yellow, Rule rule); }
}
