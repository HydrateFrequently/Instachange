using System.Collections.Generic;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// The cross at the pointer while no plan is shown: an arm for each road that the interchange would have, in its direction. It knows no type and no setting. The question for this place says it, read as for
    /// solving, so it can't show anything else than what gets built.
    /// </summary>
    internal sealed class Cross
    {
        private string m_For; private List<Leg> m_Legs;
        private static readonly List<Leg> s_None = new List<Leg>();

        /// <summary>The arms at a place, or none when the place takes no interchange. now: changes with the city, and at least once a second, because roads under it can change.</summary>
        public IReadOnlyList<Leg> At(ICity city, Choice choice, Aim aim, long now)
        {
            var q = choice.Look(aim); var told = q; if (aim.Free) { told = (Newtonsoft.Json.Linq.JObject)q.DeepClone(); told.Remove("at"); } // on free land they are the same everywhere
            string key = now + " " + told.ToString(Newtonsoft.Json.Formatting.None); if (key == m_For) return m_Legs;
            m_For = key; return m_Legs = Place.Legs(Question.Read(q.ToString(Newtonsoft.Json.Formatting.None)), city) ?? s_None;
        }
    }
}
