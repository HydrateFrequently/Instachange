using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// What decides how pulling feels. Everyone gets the usual values. Only a build with GameTest can change them while one plays, to find out what feels best (src/Test/Developer.cs).
    /// They are set by the game's main thread. The solver gets what it needs of them with the question.
    /// </summary>
    internal static class Calm
    {
        /// <summary>Right turns go along with the roads that they join, instead of being laid anew with every step.</summary>
        public static bool s_Turns = true;
        /// <summary>What was pulled stays as it is when it is let go.</summary>
        public static bool s_Stays = true;
        /// <summary>The end of a highway glides to a place that is far away.</summary>
        public static bool s_Glide = true;

        /// <summary>
        /// How the tool behaves while something is shaped, and whose solver it asks, to compare them (src/Test/Older.cs). Evening: as on 26 December 2026 before the calming (bc7f7134), every try is drawn at once.
        /// First: as in 0.1.0, the solver is only asked once something is let go. Always Now in the build that everyone gets.
        /// </summary>
        public enum Like { Now, Evening, First }
        public static volatile Like s_Like = Like.Now;
        /// <summary>The solver that is asked for the player's plans, or null for Api.Solve.</summary>
        public static volatile Func<string, Action<string>, System.Threading.CancellationToken, System.Threading.Tasks.Task<string>> s_Solver;

        /// <summary>One number that can be tuned. A value beyond its ends goes to the nearest end.</summary>
        public sealed class Tune
        {
            public string name, label, about, unit; public double least, most, step, usual; private double m_Value;
            public double value { get => m_Value; set => m_Value = double.IsNaN(value) ? usual : Math.Round(Math.Max(least, Math.Min(most, Math.Round(value / step) * step)), 3); }
            public bool Usual => Math.Abs(m_Value - usual) < 1e-6;
        }
        private static Tune New(string name, string label, string about, string unit, double least, double most, double step, double usual) => new Tune { name = name, label = label, about = about, unit = unit, least = least, most = most, step = step, usual = usual, value = usual };

        public static readonly Tune s_Ask = New("ask", "Time between questions", "How soon the solver is asked again while you pull. It never gets a new question before it has answered the last one.", "s", 0.02, 0.5, 0.01, 0.05),
            s_Give = New("give", "Time to give way", "How long other sizes may look for a way to make room while you pull. After that the last shape stays until you let go.", "s", 0, 5, 0.1, 1.5),
            s_Aside = New("aside", "Right turns move aside", "How far a right turn may go to where it has room. Beyond that all right turns are laid anew.", "m", 0, 300, 5, RightTurns.kFar),
            s_Speed = New("speed", "Glide speed", "How fast the ends of highways glide.", "m/s", 100, 3000, 50, Instachange.Glide.kFast),
            s_Hold = New("hold", "Hold back big jumps", "How long a big jump waits, in case the next shape doesn't need it. 0 is off.", "s", 0, 1, 0.05, 0),
            s_Big = New("big", "Big jump from", "A road that moves further than this at once makes a big jump.", "m", 10, 300, 5, 50);
        public static readonly IReadOnlyList<Tune> All = new[] { s_Ask, s_Give, s_Aside, s_Speed, s_Hold, s_Big };

        /// <summary>Everything as everyone has it.</summary>
        public static void Reset() { s_Turns = s_Stays = s_Glide = true; foreach (var t in All) t.value = t.usual; }
        /// <summary>All values in one line, to send them to someone.</summary>
        public static string Copy() => "Instachange pulling: " + string.Join(", ", All.Select(t => t.name + " " + t.value.ToString("0.###", CultureInfo.InvariantCulture) + " " + t.unit)) + $", calm right turns {On(s_Turns)}, keep the shape {On(s_Stays)}, glide {On(s_Glide)}" + (s_Like == Like.Now ? "" : ", solver of " + (s_Like == Like.First ? "0.1.0" : "26 December"));
        public static string Words => Copy();
        private static string On(bool on) => on ? "on" : "off";

        /// <summary>How the pull goes, or went: the seconds that the last answer took, how many metres the shape is behind the mouse, and the largest jump since the pull began.</summary>
        public static class Live { public static double answer, behind, jump; public static void Begin() { behind = jump = 0; } }

        /// <summary>How far a road moves from one shape to the other, at most, in metres. Roads that only one of them has don't count.</summary>
        public static double Jump(Drawn from, Drawn to)
        {
            if (from == null || to == null || from == to) return 0; var a = Places(from); double most = 0; foreach (var x in Places(to)) if (a.TryGetValue(x.Key, out var was)) for (int i = 0; i <= kPlaces; i++) most = Math.Max(most, (x.Value[i] - was[i]).Length); return most;
        }
        private const int kPlaces = 8;
        /// <summary>Places along each road, evenly apart.</summary>
        private static Dictionary<string, V[]> Places(Drawn d)
        {
            var r = new Dictionary<string, V[]>(); foreach (var g in d.roads.GroupBy(x => x.track ?? ""))
            {
                var line = new List<V>(); foreach (var x in g) { var c = new Curved(x.curve[0], x.curve[1], x.curve[2], x.curve[3]); for (int i = 0; i <= kPlaces; i++) line.Add(c.At(i / (double)kPlaces).Flat); }
                var far = new double[line.Count]; for (int i = 1; i < far.Length; i++) far[i] = far[i - 1] + (line[i] - line[i - 1]).Length;
                var at = new V[kPlaces + 1]; for (int i = 0, j = 0; i <= kPlaces; i++) { double s = far[far.Length - 1] * i / kPlaces; while (j < far.Length - 2 && far[j + 1] < s) j++; double l = far[j + 1] - far[j]; at[i] = line[j] + (line[j + 1] - line[j]) * (l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (s - far[j]) / l))); } r[g.Key] = at;
            }
            return r;
        }

        /// <summary>
        /// While something is pulled, a shape in which a road jumps far is not drawn at once: often the next one lies near again. After a short time it is drawn all the same.
        /// Only the drawing waits. The solver goes on from the newest shape, so a pull gets no slower.
        /// </summary>
        public sealed class Patience
        {
            private Drawn m_On, m_Next; private double m_Since = -1; private bool m_Far;
            public void Stop() { m_On = m_Next = null; m_Since = -1; }
            /// <summary>What to draw for the newest shape. pulled: whether something is being pulled right now.</summary>
            public Drawn Now(Drawn to, bool pulled, double now)
            {
                if (!pulled || s_Hold.value <= 0 || to == null || m_On == null || to.Broken || to.type != m_On.type) return Take(to); if (to == m_On) { m_Since = -1; return to; }
                if (to != m_Next) { m_Next = to; m_Far = Jump(m_On, to) > s_Big.value; } if (!m_Far) return Take(to);
                if (m_Since < 0) m_Since = now; return now - m_Since >= s_Hold.value ? Take(to) : m_On;
            }
            private Drawn Take(Drawn to) { m_On = to; m_Next = null; m_Since = -1; return to; }
        }
    }
}
