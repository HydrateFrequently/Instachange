using System.Linq;
using Instachange;
using static ApiTest;

/// <summary>Tests which region's paint counts, and when the painter is told to paint anew.</summary>
internal static class PaintChoiceTest
{
    public static void Run()
    {
        const int kUsa = 1, kEngland = 2, kGermany = 3, kJapan = 4, kChina = 5, kNewer = 99;

        Test("paint: choice, numbers of the regions", () =>
        {
            // They are in saved cities. If this fails, change the code and not the test.
            foreach (var x in new[] { ("USA", kUsa), ("England", kEngland), ("Germany", kGermany), ("Japan", kJapan), ("China", kChina) }) Check(PaintPick.Of(x.Item2)?.name == x.Item1, $"{x.Item1} is no longer {x.Item2}");
            foreach (var r in Region.All) Check(PaintPick.Number(r) != PaintPick.kNone && PaintPick.Of(PaintPick.Number(r)) == r, r.name + " has no number");
            foreach (int no in new[] { int.MinValue, -1, 0, kNewer, int.MaxValue }) Check(PaintPick.Of(no) == null, no + " is a region");
        });
        Test("paint: choice, a city keeps its region", () =>
        {
            var c = new PaintPick(true); c.Set(true, kGermany); Check(!c.Open && c.Region.name == "Germany", "without a city");
            Check(!c.Pick(kJapan) && c.Region.name == "Germany", "a pick without a city is not for a city"); c.Set(true, kJapan); Check(c.Region.name == "Japan", "the new start");
            c.Enter(PaintPick.kNone); Check(c.Open && c.City == kJapan, "a new city gets the start"); Check(c.Pick(kChina) && c.City == kChina && c.Region.name == "China", "pick");
            c.Set(true, kUsa); Check(c.City == kChina, "another start leaves the open city alone"); c.Leave(); Check(c.City == PaintPick.kNone && c.Region.name == "USA", "after the city, the start");
            c.Enter(kEngland); Check(c.Region.name == "England", "a saved city"); c.Enter(PaintPick.kNone); Check(c.City == kUsa, "a city without a region after one that has one");
        });
        Test("paint: choice, a region of a newer version", () =>
        {
            var c = new PaintPick(true); c.Set(true, kJapan); c.Enter(kNewer); Check(c.Region.name == "Japan", "looks like the start"); Check(c.City == kNewer, "and is saved as it was"); c.Pick(kNewer + 1); Check(c.City == kNewer, "only a known one can be picked");
            c.Pick(kUsa); Check(c.City == kUsa, "until the player picks"); c.Leave(); c.Set(true, kNewer); Check(c.Region.name == "USA", "a start that nobody knows"); c.Enter(PaintPick.kNone); Check(c.City == kUsa, "is not given to cities");
        });
        Test("paint: choice, when to paint anew", () =>
        {
            var c = new PaintPick(true); Check(!c.On, "off until the settings are read"); int n = c.Changes; void Is(bool changed, string what) { Check((c.Changes != n) == changed, what); n = c.Changes; }
            c.Set(true, kUsa); Is(true, "on"); c.Set(true, kUsa); Is(false, "the same again"); c.Enter(kUsa); Is(false, "a city that looks the same"); c.Pick(kUsa); Is(false, "the same region");
            c.Pick(kGermany); Is(true, "another region"); c.Set(true, kChina); Is(false, "another start with a city open"); c.Set(false, kChina); Is(true, "off"); c.Leave(); Is(true, "another region without the city");
        });
        Test("paint: choice, not ready", () =>
        {
            var c = new PaintPick(false); c.Set(true, kUsa); c.Enter(kUsa); Check(!c.On && c.Changes == 0, "on before it is ready");
        });
        Test("paint: choice, texts", () => { foreach (string s in new[] { Catalog.kPaint, Catalog.kPaintAbout, Catalog.kRegion, Catalog.kRegionAbout }.Concat(Region.All.Select(r => r.name))) Check(s.Length > 0 && s.Length <= 90, $"{s}: {s.Length} letters"); });
    }
}
