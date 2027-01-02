using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.IO.AssetDatabase;
using Colossal.Json;
using Colossal.Localization;
using Game.Input;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;
using Game.UI.Localization;
using Game.UI.Widgets;

namespace Instachange
{
    /// <summary>The mod's page in the game's options. Each public property is one line on it, and the game keeps the values in ModsSettings/Instachange.</summary>
    [FileLocation("ModsSettings/Instachange/Instachange"), SettingsUIKeyboardAction(kFreeze)]
    public sealed partial class OptionsPage : ModSetting
    {
        /// <summary>The page, or null when it could not be made: then everything is as usual.</summary>
        private static OptionsPage s_Page;
        /// <summary>While a size is changed the interchange is drawn as thick lines instead of the game's preview.</summary>
        internal static bool Lines => s_Page != null && s_Page.PerformanceRendering;

        private const string kFreeze = "Freeze";
        private static ProxyAction s_Freeze;
        /// <summary>None of the game's own keys: those are A to G, M, P to X and Z.</summary>
        [SettingsUIKeyboardBinding(BindingKeyboard.H, kFreeze)]
        public ProxyBinding Freeze { get; set; }

        /// <summary>The key counts only while the tool is in the hand.</summary>
        internal static bool Listening { set { if (s_Freeze != null) s_Freeze.shouldBeEnabled = value; } }
        internal static bool FreezePressed => s_Freeze != null && s_Freeze.WasPressedThisFrame();
        /// <summary>The key as the player reads it, or null when it has none.</summary>
        internal static string FreezeKey => s_Freeze == null || !s_Page.Freeze.isSet ? null : string.Join(" + ", s_Page.Freeze.ToHumanReadablePath());

        private OptionsPage(IMod mod) : base(mod) { }

        public bool PerformanceRendering { get; set; }
        /// <summary>Sizes may go below those of real roads: see RampSolver.Site.Tighter.</summary>
        public bool TightBends { get; set; }
        internal static bool Tight => s_Page != null && s_Page.TightBends;

        /// <summary>Experimental, so it is off until the player wants it. The game saves only what differs from a new page: a value that isn't false or 0 needs its default at the property too, and not only in SetDefaults.</summary>
        [SettingsUIHideByCondition(typeof(PaintChoice), nameof(PaintChoice.Ready), true)]
        public bool RoadPaint { get; set; }

        /// <summary>That of the open city, or else the one for new cities. The game asks for it in each frame while the page is open.</summary>
        [Exclude, SettingsUIDropdown(typeof(OptionsPage), nameof(Regions)), SettingsUIHideByCondition(typeof(PaintChoice), nameof(PaintChoice.Ready), true)]
        public int PaintRegion { get => PaintPick.Number(PaintChoice.Region); set { if (!PaintChoice.Pick(value)) NewCityRegion = value; } }

        /// <summary>What new cities start with. Not on the page, only kept with the settings.</summary>
        [SettingsUIHidden]
        public int NewCityRegion { get; set; } = PaintPick.kFirst;

        private static DropdownItem<int>[] Regions() => Region.All.Select(r => new DropdownItem<int> { value = PaintPick.Number(r), displayName = LocalizedString.Value(r.name) }).ToArray();

        /// <summary>Whether a clean-up of traffic rules saves the city first: 0 for "Don't save", or 1. With 1 the minutes stand below it.</summary>
        [SettingsUIDropdown(typeof(OptionsPage), nameof(SaveChoices))]
        public int CleanUpSaves { get; set; } = 1;

        /// <summary>The page has no field for numbers that can be typed, so this is a text. Apply leaves only its digits.</summary>
        [SettingsUITextInput, SettingsUIHideByCondition(typeof(OptionsPage), nameof(Saves), true)]
        public string CleanUpMinutes { get; set; } = SaveLimit.kUsual;

        internal static bool Saves => s_Page == null || s_Page.CleanUpSaves != 0;
        internal static int SaveMinutes => SaveLimit.Minutes(s_Page == null ? SaveLimit.kUsual : s_Page.CleanUpMinutes);
        private static DropdownItem<int>[] SaveChoices() => new[] { new DropdownItem<int> { value = 0, displayName = LocalizedString.Value(Catalog.kSavesNot) }, new DropdownItem<int> { value = 1, displayName = LocalizedString.Value(Catalog.kSavesYes) } };

        /// <summary>For players who want to try things out (owner, 27 December 2026: "some people might wanna play around with settings"), so it is off until the player wants it.</summary>
        public bool DeveloperTools { get; set; }

        /// <summary>The window beside the map that sets how pulling feels: Tuning.cs. Its cross takes the tick away.</summary>
        [SettingsUIHideByCondition(typeof(OptionsPage), nameof(DeveloperTools), true)]
        public bool TuningWindow { get; set; } = true;

        /// <summary>What the window has set. Not on the page, only kept with the settings.</summary>
        [SettingsUIHidden]
        public string TunedValues { get; set; } = "";

        internal static bool Develops => s_Page != null && s_Page.DeveloperTools;
        internal static bool Tunes => s_Page != null && s_Page.DeveloperTools && s_Page.TuningWindow;
        internal static void CloseTuning() { if (s_Page == null) return; s_Page.TuningWindow = false; s_Page.ApplyAndSave(); }
        internal static string Tuned { get => s_Page?.TunedValues; set { if (s_Page == null || s_Page.TunedValues == value) return; s_Page.TunedValues = value; s_Page.ApplyAndSave(); } }

        /// <summary>The game calls this after each change on the page.</summary>
        public override void Apply() { CleanUpMinutes = SaveLimit.Typed(CleanUpMinutes); base.Apply(); PaintChoice.Set(RoadPaint, NewCityRegion); }

        public override void SetDefaults() { PerformanceRendering = TightBends = RoadPaint = false; NewCityRegion = PaintPick.kFirst; CleanUpSaves = 1; CleanUpMinutes = SaveLimit.kUsual; DeveloperTools = false; TuningWindow = true; TunedValues = ""; Calm.Reset(); }

        /// <summary>What a build with GameTest has more on the page: src/Test/Developer.cs.</summary>
        partial void MoreWords(Dictionary<string, string> words);

        public static void Add(IMod mod)
        {
            try
            {
                var page = new OptionsPage(mod); page.SetDefaults(); var manager = GameManager.instance.localizationManager; var texts = new Dictionary<string, string> { [page.GetSettingsLocaleID()] = Name.kShown };
                Action<string, string, string> line = (name, label, about) => { texts[page.GetOptionLabelLocaleID(name)] = label; texts[page.GetOptionDescLocaleID(name)] = about; };
                line(nameof(PerformanceRendering), Catalog.kLines, Catalog.kLinesAbout); line(nameof(TightBends), Catalog.kTight, Catalog.kTightAbout); line(nameof(Freeze), Catalog.kFreeze, Catalog.kFreezeAbout); line(nameof(RoadPaint), Catalog.kPaint, Catalog.kPaintAbout); line(nameof(PaintRegion), Catalog.kRegion, Catalog.kRegionAbout); line(nameof(CleanUpSaves), Catalog.kSaves, Catalog.kSavesAbout); line(nameof(CleanUpMinutes), Catalog.kMinutes, Catalog.kMinutesAbout); line(nameof(DeveloperTools), Catalog.kDeveloper, Catalog.kDeveloperAbout); line(nameof(TuningWindow), Catalog.kTuning, Catalog.kTuningAbout);
                texts[page.GetBindingKeyLocaleID(kFreeze)] = Catalog.kFreeze; texts[page.GetBindingMapLocaleID()] = Name.kShown; page.MoreWords(texts); var words = new MemorySource(texts);
                foreach (string locale in manager.GetSupportedLocales()) manager.AddSource(locale, words);
                page.RegisterInOptionsUI(); s_Page = page;
                try { page.RegisterKeyBindings(); s_Freeze = page.GetAction(kFreeze); } catch (Exception e) { Mod.log.Warn("No key to freeze: " + e); }
                AssetDatabase.global.LoadSettings("Instachange", page, new OptionsPage(mod)); PaintChoice.Set(page.RoadPaint, page.NewCityRegion);
            }
            catch (Exception e) { Mod.log.Warn("No page in the game's options: " + e); }
        }

        public static void Remove() { s_Page?.UnregisterInOptionsUI(); s_Page = null; s_Freeze = null; }
    }
}
