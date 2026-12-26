using System;
using System.Linq;

namespace Instachange
{
    /// <summary>
    /// Which region's paint counts now: that of the open city, or the one that new cities start with. Regions are kept as numbers, in cities and in the settings. Knows nothing of the game.
    /// </summary>
    internal sealed class PaintPick
    {
        /// <summary>A region's number is its place here. Cities have them in their saves, so only ever add at the end. 0 is no region.</summary>
        private static readonly string[] s_Numbers = { "", "USA", "England", "Germany", "Japan", "China" };
        public const int kNone = 0, kFirst = 1;

        /// <summary>The number of a region, or kNone.</summary>
        public static int Number(Region region) => Math.Max(kNone, Array.IndexOf(s_Numbers, region.name));
        /// <summary>The region with this number, or null when this version does not know it.</summary>
        public static Region Of(int number) => number <= kNone || number >= s_Numbers.Length ? null : Region.All.FirstOrDefault(r => r.name == s_Numbers[number]);

        private readonly bool m_Ready;
        private bool m_On;
        private int m_Start = kFirst;

        /// <summary>The region for new cities, as it was set.</summary>
        public int Start => m_Start;

        /// <summary>While the feature isn't ready it is off, whatever is set.</summary>
        public PaintPick(bool ready) { m_Ready = ready; }

        public bool On => m_Ready && m_On;
        /// <summary>The number that the open city has and is saved with, or kNone without a city. It may be one that only a newer version knows: then it stays until the player picks another.</summary>
        public int City { get; private set; }
        public bool Open { get; private set; }
        public Region Region => Of(City) ?? Of(m_Start) ?? Of(kFirst);
        /// <summary>Goes up when On or Region has become another.</summary>
        public int Changes { get; private set; }

        /// <summary>What the player has set for all cities. An open city keeps its region.</summary>
        public void Set(bool on, int start) => Change(() => { m_On = on; m_Start = start; });
        /// <summary>A city is opened. One that has no region yet gets the one for new cities, and keeps it.</summary>
        public void Enter(int number) => Change(() => { Open = true; City = number > kNone ? number : Number(Of(m_Start) ?? Of(kFirst)); });
        /// <summary>No city is open: the main menu, or the map editor.</summary>
        public void Leave() => Change(() => { Open = false; City = kNone; });
        /// <summary>The player picks another region for the open city. False without one: then it is the start for new cities.</summary>
        public bool Pick(int number) { if (!Open) return false; if (Of(number) != null) Change(() => City = number); return true; }

        private void Change(Action what) { bool on = On; var region = Region; what(); if (On != on || Region != region) Changes++; }
    }
}
