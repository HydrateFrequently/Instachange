using System;
using System.Collections.Generic;
using System.Linq;

namespace Instachange
{
    /// <summary>How far a test is and how long it still takes, for the line on the screen. Knows nothing of the game.</summary>
    internal sealed class Progress
    {
        /// <summary>Seconds that a case of each group usually takes. Measured in the game on 27 December 2026; road ends, editing and joined ends are guesses until they have run there.</summary>
        private static readonly Dictionary<string, double> s_Usual = new Dictionary<string, double>
        {
            { "first", 16 }, { "types", 5 }, { "roads there", 7 }, { "spokes", 6 }, { "does not fit", 5 }, { "clean-up", 39 }, { "saved", 15 }, { "shaping", 39 }, { "other kinds", 12 }, { "options", 7 }, { "flip", 8 }, { "ramps", 31 }, { "lanes", 5 }, { "hill", 5 }, { "angles", 6 }, { "joined ends", 25 }, { "undo", 20 }, { "tight", 7 }, { "ditches", 15 }, { "paint", 75 },
            { "road ends", 22 }, { "editing", 75 }, { "waits", 44 }, { "symmetry", 16 }, { "outer ramps", 16 }, { "presets", 22 }, { "elevation", 20 }, { "one undo", 40 }, { "cross", 22 }, { "panel", 68 }, { "without the traffic mods", 8 }
        };
        /// <summary>The names of the groups as a player reads them.</summary>
        private static readonly Dictionary<string, string> s_Names = new Dictionary<string, string>
        {
            { "first", "First look" }, { "types", "All types" }, { "roads there", "On roads that are there" }, { "spokes", "Many legs" }, { "does not fit", "Shapes that don't fit" }, { "clean-up", "Clean-up" }, { "saved", "Save and load" }, { "shaping", "Shaping" },
            { "other kinds", "Other ramp types" }, { "options", "Options" }, { "flip", "Flip" }, { "ramps", "Pulled ramps" }, { "lanes", "Lanes" }, { "hill", "On a hill" }, { "angles", "Angles" }, { "joined ends", "Joined road ends" }, { "undo", "Undo" }, { "tight", "Tight bends" }, { "ditches", "Ditches" }, { "paint", "Paint" }, { "my city", "Your city" },
            { "road ends", "Bent roads and fast pulls" }, { "editing", "Changed again and again" }, { "waits", "Waiting after a pull" }, { "symmetry", "All of a kind together" }, { "outer ramps", "Right turns pulled in" }, { "presets", "Preset squares" }, { "elevation", "Raised and lowered" }, { "one undo", "One Undo for each change" }, { "cross", "The cross at the mouse" }, { "panel", "The panel" }, { "without the traffic mods", "Without the traffic mods" }
        };
        /// <summary>So many seconds have to pass before this computer's own speed counts as much as the usual times.</summary>
        private const double kTrust = 120;

        private readonly List<string> m_Cases; // the group of each case, in order
        private readonly List<string> m_Groups;
        private double m_Spent, m_Usual;
        private string m_Name;

        public Progress(IEnumerable<string> groupOfEachCase) { m_Cases = groupOfEachCase.ToList(); m_Groups = m_Cases.Distinct().ToList(); }

        public int All => m_Cases.Count;
        public int Done { get; private set; }
        private static double Usual(string group) => s_Usual.TryGetValue(group, out double s) ? s : 20;

        public void Begin(string name) => m_Name = name;
        public void End(double seconds) { if (Done >= All) return; m_Spent += seconds; m_Usual += Usual(m_Cases[Done++]); }

        /// <summary>The case was left out, so its time says nothing about how fast this computer is.</summary>
        public void Skip() { if (Done < All) Done++; }

        /// <summary>Seconds that are left, when the case that runs now has taken so many.</summary>
        public double Left(double now)
        {
            if (Done >= All) return 0; double pace = (m_Spent + kTrust) / (m_Usual + kTrust), left = m_Cases.Skip(Done + 1).Sum(Usual) * pace; return left + Math.Max(0, Usual(m_Cases[Done]) * pace - now);
        }

        /// <summary>From 0 to 1, by time and not by cases, because some take ten times as long as others.</summary>
        public double Part(double now) { double left = Left(now), spent = m_Spent + now; return spent + left <= 0 ? 0 : spent / (spent + left); }

        /// <summary>For the question before it starts: seconds for all of these, with loading the city.</summary>
        public static double Whole(IEnumerable<string> groupOfEachCase) => 45 + groupOfEachCase.Sum(Usual);
        public static string Words(double seconds) { int m = Math.Max(2, (int)Math.Ceiling(seconds / 60)); return m < 60 ? $"about {m} minutes" : $"about {m / 60} h {(m % 60 + 4) / 5 * 5 % 60} min"; }

        public string Title { get { if (Done >= All) return "Automatic test"; string g = m_Cases[Done]; return $"Automatic test, part {m_Groups.IndexOf(g) + 1} of {m_Groups.Count}: {(s_Names.TryGetValue(g, out string n) ? n : g)}"; } }
        public string Time(double now) { int m = (int)Math.Ceiling(Left(now) / 60); return m <= 1 ? "About a minute left" : m < 60 ? $"About {m} minutes left" : $"About {m / 60} h {m % 60} min left"; }
        public string Now => m_Name ?? "Loading the city";
        public string Count => $"{Done} of {All} done";
    }
}
