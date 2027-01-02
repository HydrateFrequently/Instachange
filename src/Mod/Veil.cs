using System;
using System.Collections.Generic;

namespace Instachange
{
    /// <summary>What Veil needs of the city.</summary>
    internal interface IVeiled<T>
    {
        bool There(T e);
        bool Hidden(T e);
        /// <summary>Gives them Hidden, or takes it away.</summary>
        void Hide(List<T> which, bool on);
        /// <summary>One copy of an old road is not drawn any more, or drawn again.</summary>
        void Flag(T e, bool on);
        bool Flagged(T e);
        /// <summary>The game looks at them again before it draws.</summary>
        void Again(List<T> which);
    }

    /// <summary>
    /// Remembers what the preview has hidden, so that all of it comes back whatever happens in between. What is hidden is noted BEFORE it is hidden, and struck off only once it is seen to be back, one by one if need be.
    /// What the game has hidden itself is never noted. Without anything of the game, so that tests/Stage/Veils.cs can break it in each step.
    /// </summary>
    internal sealed class Veil<T>
    {
        private readonly IVeiled<T> m_City;
        private readonly HashSet<T> m_Flagged = new HashSet<T>(), m_Hidden = new HashSet<T>();
        private readonly List<T> m_Some = new List<T>(), m_First = new List<T>();
        internal Veil(IVeiled<T> city) { m_City = city; }

        internal int Flags => m_Flagged.Count;
        internal int Things => m_Hidden.Count;
        internal bool Empty => m_Flagged.Count == 0 && m_Hidden.Count == 0;

        /// <summary>Not drawn: copies of what goes. all: every copy that goes now, also those that are flagged already.</summary>
        internal void Flag(List<T> all)
        {
            m_Some.Clear(); foreach (var e in m_Flagged) if (!m_City.There(e)) m_Some.Add(e); foreach (var e in m_Some) m_Flagged.Remove(e);
            m_Some.Clear(); foreach (var e in all) if (!m_City.Flagged(e)) { m_Flagged.Add(e); m_City.Flag(e, true); m_Some.Add(e); } m_City.Again(m_Some);
        }

        /// <summary>The copies which are new are drawn again, until the next Flag.</summary>
        internal void Unflag(Func<T, bool> which)
        {
            m_Some.Clear(); foreach (var e in m_Flagged) if (m_City.There(e) && which(e)) m_Some.Add(e); foreach (var e in m_Some) m_City.Flag(e, false); m_City.Again(m_Some); foreach (var e in m_Some) m_Flagged.Remove(e);
        }

        /// <summary>Hides these and shows again whatever was hidden before and isn't among them.</summary>
        internal void Hide(HashSet<T> want)
        {
            m_Some.Clear(); foreach (var e in m_Hidden) if (!want.Contains(e)) m_Some.Add(e); Show(m_Some);
            m_First.Clear(); m_Some.Clear(); foreach (var e in want) if (m_City.There(e) && !m_City.Hidden(e)) { if (m_Hidden.Add(e)) m_First.Add(e); m_Some.Add(e); }
            if (m_Some.Count > 0) m_City.Hide(m_Some, true); m_City.Again(m_First); // the others are drawn as hidden already
        }

        /// <summary>For a moment inside one frame, while the game checks: Hide or Back has to follow before anything is drawn.</summary>
        internal void Lift() { m_Some.Clear(); foreach (var e in m_Hidden) if (m_City.There(e) && m_City.Hidden(e)) m_Some.Add(e); if (m_Some.Count > 0) m_City.Hide(m_Some, false); }

        /// <summary>What something else has brought back is hidden again.</summary>
        internal void Keep() { m_Some.Clear(); foreach (var e in m_Hidden) if (m_City.There(e) && !m_City.Hidden(e)) m_Some.Add(e); if (m_Some.Count > 0) m_City.Hide(m_Some, true); }

        private void Show(List<T> which)
        {
            if (which.Count == 0) return; m_First.Clear(); foreach (var e in which) if (m_City.There(e)) m_First.Add(e);
            if (m_First.Count > 0) { m_City.Hide(m_First, false); m_City.Again(m_First); } foreach (var e in which) m_Hidden.Remove(e);
        }

        /// <summary>All is as it is. Never throws. False when something could not be brought back: then it is still noted, for another try.</summary>
        internal bool Back()
        {
            var one = new List<T>(1); var all = new List<T>(m_Hidden); try { Show(all); } catch (Exception) { }
            foreach (var e in new List<T>(m_Hidden)) try { one.Clear(); one.Add(e); if (m_City.There(e)) { m_City.Hide(one, false); m_City.Again(one); } m_Hidden.Remove(e); } catch (Exception) { }
            foreach (var e in new List<T>(m_Flagged)) try { one.Clear(); one.Add(e); if (m_City.There(e)) { m_City.Flag(e, false); m_City.Again(one); } m_Flagged.Remove(e); } catch (Exception) { }
            return Empty;
        }
    }
}
