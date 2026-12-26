using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.IO.AssetDatabase;
using Colossal.Json;
using Colossal.Localization;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;
using Game.UI.Localization;
using Game.UI.Widgets;

namespace Instachange
{
    /// <summary>The mod's page in the game's options. Each public property is one line on it, and the game keeps the values in ModsSettings/Instachange.</summary>
    [FileLocation("ModsSettings/Instachange/Instachange")]
    public sealed partial class OptionsPage : ModSetting
    {
        /// <summary>The page, or null when it could not be made: then everything is as usual.</summary>
        private static OptionsPage s_Page;
        /// <summary>While a size is changed the interchange is drawn as thick lines instead of the game's preview.</summary>
        internal static bool Lines => s_Page != null && s_Page.PerformanceRendering;

        private OptionsPage(IMod mod) : base(mod) { }

        public bool PerformanceRendering { get; set; }

        // The game saves only what differs from a new page, so a value that isn't false or 0 needs its default here too, and not only in SetDefaults.
        [SettingsUIHideByCondition(typeof(PaintChoice), nameof(PaintChoice.Ready), true)]
        public bool RoadPaint { get; set; } = true;

        /// <summary>That of the open city, or else the one for new cities. The game asks for it in each frame while the page is open.</summary>
        [Exclude, SettingsUIDropdown(typeof(OptionsPage), nameof(Regions)), SettingsUIHideByCondition(typeof(PaintChoice), nameof(PaintChoice.Ready), true)]
        public int PaintRegion { get => PaintPick.Number(PaintChoice.Region); set { if (!PaintChoice.Pick(value)) NewCityRegion = value; } }

        /// <summary>What new cities start with. Not on the page, only kept with the settings.</summary>
        [SettingsUIHidden]
        public int NewCityRegion { get; set; } = PaintPick.kFirst;

        private static DropdownItem<int>[] Regions() => Region.All.Select(r => new DropdownItem<int> { value = PaintPick.Number(r), displayName = LocalizedString.Value(r.name) }).ToArray();

        /// <summary>The game calls this after each change on the page.</summary>
        public override void Apply() { base.Apply(); PaintChoice.Set(RoadPaint, NewCityRegion); }

        public override void SetDefaults() { PerformanceRendering = false; RoadPaint = true; NewCityRegion = PaintPick.kFirst; MoreDefaults(); }

        /// <summary>What a build with GameTest has more on the page: src/Test/Developer.cs.</summary>
        partial void MoreDefaults();
        partial void MoreWords(Dictionary<string, string> words);

        public static void Add(IMod mod)
        {
            try
            {
                var page = new OptionsPage(mod); page.SetDefaults(); var manager = GameManager.instance.localizationManager; var texts = new Dictionary<string, string> { [page.GetSettingsLocaleID()] = "Instachange" };
                Action<string, string, string> line = (name, label, about) => { texts[page.GetOptionLabelLocaleID(name)] = label; texts[page.GetOptionDescLocaleID(name)] = about; };
                line(nameof(PerformanceRendering), Catalog.kLines, Catalog.kLinesAbout); line(nameof(RoadPaint), Catalog.kPaint, Catalog.kPaintAbout); line(nameof(PaintRegion), Catalog.kRegion, Catalog.kRegionAbout); page.MoreWords(texts); var words = new MemorySource(texts);
                foreach (string locale in manager.GetSupportedLocales()) manager.AddSource(locale, words);
                page.RegisterInOptionsUI(); s_Page = page; AssetDatabase.global.LoadSettings("Instachange", page, new OptionsPage(mod)); PaintChoice.Set(page.RoadPaint, page.NewCityRegion);
            }
            catch (Exception e) { Mod.log.Warn("No page in the game's options: " + e); }
        }

        public static void Remove() { s_Page?.UnregisterInOptionsUI(); s_Page = null; }
    }
}
