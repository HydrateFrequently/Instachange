using System;
using System.Linq;

namespace Instachange
{
    /// <summary>
    /// Whether a clean-up saves the city first (owner, 30 December 2026: a limit on how often, on the mod's page in the options, from "Don't save" to minutes that the player types).
    /// The save is the player's only way back, so another city, a save that failed and one that was deleted all mean a new save. Knows nothing of the game.
    /// </summary>
    internal sealed class SaveLimit
    {
        /// <summary>A new save, the last one is new enough, or the player wants none.</summary>
        internal enum Way { Save, Kept, None }

        /// <summary>The minutes at first, as they stand in their field.</summary>
        public const string kUsual = "10";

        private int m_City;
        private double m_At;
        private string m_Name;

        /// <summary>What stays of what was typed: up to four digits.</summary>
        public static string Typed(string text) => new string((text ?? "").Where(c => c >= '0' && c <= '9').Take(4).ToArray());

        /// <summary>An empty field is 0: a save before every clean-up.</summary>
        public static int Minutes(string typed) => int.TryParse(Typed(typed), out int m) ? m : 0;

        /// <summary>What to do in this city now, in seconds of a clock that never goes back. "there" says whether a save with that name still exists.</summary>
        public Way Choose(bool saves, int minutes, int city, double now, Func<string, bool> there)
        {
            if (!saves) return Way.None; return m_Name != null && m_City == city && now - m_At < minutes * 60.0 && there(m_Name) ? Way.Kept : Way.Save;
        }

        /// <summary>The city was saved. Only for saves that the game says are there.</summary>
        public void Saved(int city, double now, string name) { m_City = city; m_At = now; m_Name = name; }

        /// <summary>The age of the last save in minutes, rounded up, for the question.</summary>
        public int Age(double now) => Math.Max(1, (int)Math.Ceiling((now - m_At) / 60));

        /// <summary>The names of the texts of the question and of its button.</summary>
        public static string Question(Way way, bool whole) => (whole ? "CLEAN_WARN_CITY" : "CLEAN_WARN") + (way == Way.Kept ? "_KEPT" : way == Way.None ? "_NONE" : "");
        public static string Button(Way way) => way == Way.Save ? "CLEAN_YES" : "CLEAN_YES_ONLY";
    }
}
