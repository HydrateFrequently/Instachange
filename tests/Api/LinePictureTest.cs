using System;
using Instachange;
using static ApiTest;

/// <summary>Tests what is read from the picture of a line, with pictures made up here.</summary>
internal static class LinePictureTest
{
    private const int kWide = 64, kHigh = 256;
    private static LinePicture See(Func<int, int, bool> paint, int r = 230, int g = 230, int b = 225, double blue = 1)
    {
        var p = new byte[4 * kWide * kHigh]; for (int y = 0; y < kHigh; y++) for (int x = 0; x < kWide; x++) if (paint(x, y)) { int i = 4 * (y * kWide + x); p[i] = (byte)r; p[i + 1] = (byte)g; p[i + 2] = (byte)b; p[i + 3] = 220; }
        return LinePicture.Of(p, kWide, kHigh, 1, 1, blue);
    }

    public static void Run()
    {
        Test("paint: what a picture of a line shows", () =>
        {
            var s = See((x, y) => x >= 16 && x < 48); Check(s.lines == 1 && s.Solid && !s.yellow && Math.Abs(s.wide - 0.5) < 1e-9 && Math.Abs(s.aside) < 1e-9, $"a line: {s.lines}, {s.along}, {s.wide}");
            var worn = new Random(1); s = See((x, y) => x >= 16 && x < 48 && worn.NextDouble() > 0.2); Check(s.lines == 1 && s.Solid && Math.Abs(s.wide - 0.5) < 0.02, $"a worn one: {s.lines}, {s.along}, {s.wide}");
            s = See((x, y) => x >= 16 && x < 48 && y < 64); Check(s.lines == 1 && !s.Solid && Math.Abs(s.along - 0.25) < 1e-9, $"dashes: {s.lines}, {s.along}");
            s = See((x, y) => x < 20 || x >= 44); Check(s.lines == 2 && s.Solid && s.wide == 1, $"two lines: {s.lines}, {s.wide}"); s = See((x, y) => x < 32); Check(Math.Abs(s.aside + 0.25) < 1e-9, $"to the left: {s.aside}");
            Check(See((x, y) => x > 9, 220, 160, 40).yellow, "yellow"); Check(See((x, y) => x > 9, 230, 230, 225, 0.2).yellow, "white, made yellow"); Check(!See((x, y) => x > 9, 200, 40, 30).yellow, "red is not yellow"); Check(See((x, y) => false).lines == 0, "nothing");
        });
    }
}
