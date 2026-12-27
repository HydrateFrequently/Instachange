namespace Instachange
{
    /// <summary>
    /// The pieces that make pulling calmer. All of them are always on. Only a build with GameTest can switch them off, each for itself, so that one can feel in the game what each of them does (src/Test/Developer.cs).
    /// </summary>
    internal static class Calm
    {
        /// <summary>Right turns go along with the roads that they join, instead of being laid anew with every step.</summary>
        public static bool s_Turns = true;
        /// <summary>What was pulled stays as it is when it is let go.</summary>
        public static bool s_Stays = true;
        /// <summary>The end of a highway glides to a place that is far away.</summary>
        public static bool s_Glide = true;
        public static string Words => $"calm right turns {On(s_Turns)}, shape stays {On(s_Stays)}, glide {On(s_Glide)}";
        private static string On(bool on) => on ? "on" : "off";
    }
}
