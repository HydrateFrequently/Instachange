using System;

namespace Instachange
{
    /// <summary>
    /// What a picture of a painted line shows: how wide the paint is, whether it goes on without gaps, and whether it is yellow. The picture is the one that the game lays along a road: its columns
    /// lie side by side across the line, its rows follow each other along it. Knows nothing of the game.
    /// </summary>
    internal sealed class LinePicture
    {
        /// <summary>From the left side of the first line to the right side of the last, as a part of the picture's width; and how far their middle is from the picture's, to the right.</summary>
        public double wide, aside;
        /// <summary>How many lines lie side by side. 0: there is no paint.</summary>
        public int lines;
        /// <summary>The part of the length that is painted.</summary>
        public double along;
        public bool yellow;
        /// <summary>Paint is worn, so a few rows without it are no gap.</summary>
        public bool Solid => lines > 0 && along > 0.95;

        /// <summary>rgba: four bytes for each point, row by row. tint: the colour that the game multiplies the picture with, 0 to 1.</summary>
        public static LinePicture Of(byte[] rgba, int columns, int rows, double red = 1, double green = 1, double blue = 1)
        {
            var r = new LinePicture(); int most = 0; for (int i = 0; i < columns * rows; i++) most = Math.Max(most, rgba[4 * i + 3]); if (most < 16) return r;
            Func<int, int, bool> on = (x, y) => rgba[4 * (y * columns + x) + 3] * 2 >= most; var times = new int[columns]; int top = 0;
            for (int x = 0; x < columns; x++) { for (int y = 0; y < rows; y++) if (on(x, y)) times[x]++; top = Math.Max(top, times[x]); }
            // A column is part of a line when it has at least half as much paint as the fullest. So dashes count as well as a line without gaps.
            int first = -1, last = -1; for (int x = 0; x < columns; x++) { if (times[x] * 2 < top) continue; if (first < 0) first = x; if (last < 0 || x - last > 2) r.lines++; last = x; }
            r.wide = (last - first + 1) / (double)columns; r.aside = (first + last + 1) / 2.0 / columns - 0.5; int full = 0, inside = 0; double sr = 0, sg = 0, sb = 0;
            for (int x = first; x <= last; x++) if (times[x] * 2 >= top) inside++;
            for (int y = 0; y < rows; y++)
            {
                int n = 0; for (int x = first; x <= last; x++) if (times[x] * 2 >= top && on(x, y)) { n++; int i = 4 * (y * columns + x); sr += rgba[i]; sg += rgba[i + 1]; sb += rgba[i + 2]; }
                if (n * 5 >= inside * 2) full++;
            }
            r.along = full / (double)rows; sr *= red; sg *= green; sb *= blue; r.yellow = sb < 0.7 * sr && sg > 0.4 * sr; return r;
        }
    }
}
