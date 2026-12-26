using System;
using System.Collections.Generic;
using Colossal.IO.AssetDatabase;
using Colossal.Localization;
using Game.Input;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;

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

        public override void SetDefaults() { PerformanceRendering = TightBends = false; MoreDefaults(); }

        /// <summary>What a build with GameTest has more on the page: src/Test/Developer.cs.</summary>
        partial void MoreDefaults();
        partial void MoreWords(Dictionary<string, string> words);

        public static void Add(IMod mod)
        {
            try
            {
                var page = new OptionsPage(mod); page.SetDefaults(); var manager = GameManager.instance.localizationManager; string name = nameof(PerformanceRendering);
                var texts = new Dictionary<string, string> { [page.GetSettingsLocaleID()] = "Instachange", [page.GetOptionLabelLocaleID(name)] = Catalog.kLines, [page.GetOptionDescLocaleID(name)] = Catalog.kLinesAbout,
                    [page.GetOptionLabelLocaleID(nameof(TightBends))] = Catalog.kTight, [page.GetOptionDescLocaleID(nameof(TightBends))] = Catalog.kTightAbout,
                    [page.GetOptionLabelLocaleID(nameof(Freeze))] = Catalog.kFreeze, [page.GetOptionDescLocaleID(nameof(Freeze))] = Catalog.kFreezeAbout, [page.GetBindingKeyLocaleID(kFreeze)] = Catalog.kFreeze, [page.GetBindingMapLocaleID()] = "Instachange" }; page.MoreWords(texts); var words = new MemorySource(texts);
                foreach (string locale in manager.GetSupportedLocales()) manager.AddSource(locale, words);
                page.RegisterInOptionsUI(); s_Page = page;
                try { page.RegisterKeyBindings(); s_Freeze = page.GetAction(kFreeze); } catch (Exception e) { Mod.log.Warn("No key to freeze: " + e); }
                AssetDatabase.global.LoadSettings("Instachange", page, new OptionsPage(mod));
            }
            catch (Exception e) { Mod.log.Warn("No page in the game's options: " + e); }
        }

        public static void Remove() { s_Page?.UnregisterInOptionsUI(); s_Page = null; s_Freeze = null; }
    }
}
