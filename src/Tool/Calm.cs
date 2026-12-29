using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// What decides how pulling feels. The usual values count, unless the player has "Developer tools" on in the options and sets others in the tuning window (src/Mod/Tuning.cs).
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
        /// <summary>A pull keeps up with a quick mouse: where nothing fits, the newest place of the mouse is asked for before other sizes give way for an old one, and they give way in fewer steps.</summary>
        public static bool s_Quick = true;

        /// <summary>The ramp that is pulled follows the mouse at once as an outline, until its solved shape is there.</summary>
        public static bool s_Outline = true;

        /// <summary>A right turn that is pulled inward goes inside the loops and flyovers of its corner.</summary>
        public static bool s_Inside = true;

        /// <summary>A highway ends right after its last ramp. Off: it goes on until its two directions are level, as in 0.2.0.</summary>
        public static bool s_Short = true;

        /// <summary>A pull of this point on which nothing fitted leaves everything as it was. The ends and bends of a road can snap to another one, and say themselves why they can't.</summary>
        public static bool Stays(string knob) => knob != Settings.kStub && knob != Drawn.kBend;
        /// <summary>No other size gives way for it, so there is nothing more to look for once the last question of the pull was refused: one ramp alone (Shift), or an outer ramp that goes inward. by: how much larger the size was to get.</summary>
        public static bool Firm(string knob, bool alone, double by) => alone || knob == Settings.kOuter && by < 0;

        /// <summary>
        /// How the tool behaves while something is shaped, and whose solver it asks, to compare them (src/Test/Older.cs). Evening: as on 26 December 2026 before the calming (bc7f7134), every try is drawn at once.
        /// First: as in 0.1.0, the solver is only asked once something is let go. Always Now in the build that everyone gets.
        /// </summary>
        public enum Like { Now, Evening, First }
        public static volatile Like s_Like = Like.Now;
        /// <summary>The older ways to pull did without these. 0.1.0 had a dashed line at the mouse, and the outline stands in for it.</summary>
        public static bool Quick => s_Quick && s_Like == Like.Now;
        public static bool Outlined => s_Outline && s_Like != Like.Evening;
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

        public static readonly Tune s_Ask = New("ask", "Time between searches", "How soon a new shape is looked for while you pull. Less follows the mouse more closely. A search always ends before the next one.", "s", 0.02, 0.5, 0.01, 0.05),
            s_Give = New("give", "Time to give way", "How long other sizes may look for a way to make room while you pull. After that the last shape stays until you let go.", "s", 0, 5, 0.1, 1.5),
            s_Aside = New("aside", "Right turns move aside", "How far a right turn may go to where it has room. Beyond that all right turns are laid anew.", "m", 0, 300, 5, RightTurns.kFar),
            s_Speed = New("speed", "Glide speed", "How fast the ends of highways glide.", "m/s", 300, 3000, 50, Instachange.Glide.kFast),
            s_Hold = New("hold", "Hold back big jumps", "How long a big jump waits, in case the next shape doesn't need it. 0 is off.", "s", 0, 1, 0.05, 0),
            s_Big = New("big", "Big jump from", "A road that moves further than this at once makes a big jump.", "m", 10, 300, 5, 50),
            s_Tries = New("tries", "Show tries up to", "A shape that is not finished yet is shown when no road in it moves further than this. 0 shows only finished ones, 300 shows all.", "m", 0, 300, 5, 0),
            s_Wait = New("wait", "Longest wait after letting go", "After that it keeps the best shape that it has found. 8 is off.", "s", 0.3, 8, 0.1, 1),
            s_Room = New("room", "Shift: others make room", "How much other ramps may change when the pulled one has no room. 0 stops it there.", "%", 0, 100, 10, 100);
        public static readonly IReadOnlyList<Tune> All = new[] { s_Ask, s_Give, s_Aside, s_Speed, s_Hold, s_Big, s_Tries, s_Wait, s_Room };

        /// <summary>Everything as everyone has it.</summary>
        public static void Reset() { s_Turns = s_Stays = s_Glide = s_Quick = s_Outline = s_Inside = s_Short = true; foreach (var t in All) t.value = t.usual; }
        /// <summary>All values in one line, to send them to someone.</summary>
        public static string Copy() => Name.kShown + ", pulling: " + string.Join(", ", All.Select(t => t.name + " " + t.value.ToString("0.###", CultureInfo.InvariantCulture) + " " + t.unit)) + $", calm right turns {On(s_Turns)}, keep the shape {On(s_Stays)}, glide {On(s_Glide)}, quick pulls {On(s_Quick)}, outline {On(s_Outline)}, inside loops {On(s_Inside)}, short road ends {On(s_Short)}" + (s_Like == Like.Now ? "" : ", solver of " + (s_Like == Like.First ? "0.1.0" : "26 December"));
        public static string Words => Copy();
        private static string On(bool on) => on ? "on" : "off";

        /// <summary>How the pull goes, or went: the seconds that the last answer took, how many metres the shape is behind the mouse, the largest jump since the pull began, and the seconds that the last one took after it was let go, until it could be built.</summary>
        public static class Live { public static double answer, behind, jump, after; public static void Begin() { behind = jump = 0; } }

        /// <summary>
        /// How long it may go on after something was let go. It is a time on the clock, the same on every computer: a slower one gets less far in it.
        /// Short before its end the last shape that fitted is asked for once more with its sizes held, because its roads still have to come to lie on the ground.
        /// </summary>
        public sealed class Limit
        {
            private double m_From = -1; private const double kBack = 0.25, kLate = 0.05;
            public bool On => m_From >= 0;
            public void Begin(double now) { m_From = Quick && s_Wait.value < s_Wait.most ? now : -1; }
            public void Stop() { m_From = -1; }
            private double End => m_From + s_Wait.value;
            /// <summary>The seconds for the next question, of so many usual ones.</summary>
            public double Seconds(double now, double usual) => On ? Math.Max(0.1, Math.Min(usual, End - (now < End - kBack - 0.1 ? kBack : 0) - now)) : usual;
            /// <summary>There is no time left to look further.</summary>
            public bool Back(double now) => On && now >= End - kBack + kLate;
            /// <summary>The last question may have ended only because its time was up.</summary>
            public bool Spent(double now) => On && now >= End - kBack - 0.02;
            /// <summary>Whatever is there now has to stay.</summary>
            public bool Over(double now) => On && now >= End;
        }

        /// <summary>
        /// The time for all searches of one change in the panel or at an arrow together. Up to seven of them follow each other while sizes give way, and each could take its eight seconds:
        /// a Stack with pulled ramps was searched for 30 seconds when it was turned (owner's recording, 27 December 2026). The owner picked eight seconds in all; with four, 6 of 336 changes ended red that fit after a longer search.
        /// </summary>
        public sealed class Span
        {
            private double m_From = -1; public static double s_Most = 8; private const double kLeast = 0.5;
            public void Begin(double now) { m_From = Quick ? now : -1; }
            public void Stop() { m_From = -1; }
            /// <summary>The last question, which asks for the best step once more, has to fit in as well.</summary>
            private double End => m_From + s_Most - kLeast;
            /// <summary>The seconds for the next question, of so many usual ones. nearest: it looks for the plan that comes nearest too, for half as long again.</summary>
            public double Seconds(double now, double usual, bool nearest = false) => m_From < 0 ? usual : Math.Max(kLeast, Math.Min(usual, (End - now) / (nearest ? 1.5 : 1)));
            /// <summary>No further step is tried.</summary>
            public bool Over(double now) => m_From >= 0 && now >= End;
        }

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
