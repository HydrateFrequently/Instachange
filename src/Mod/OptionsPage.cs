using System;
using System.Collections.Generic;
using Colossal.IO.AssetDatabase;
using Colossal.Localization;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;

namespace Instachange
{
    /// <summary>The mod's page in the game's options. Each public property is one line on it, and the game keeps the values in ModsSettings/Instachange.</summary>
    [FileLocation("ModsSettings/Instachange/Instachange")]
    public sealed class OptionsPage : ModSetting
    {
        /// <summary>The page, or null when it could not be made: then everything is as usual.</summary>
        private static OptionsPage s_Page;
        /// <summary>While a size is changed the interchange is drawn as thick lines instead of the game's preview.</summary>
        internal static bool Lines => s_Page != null && s_Page.PerformanceRendering;

        private OptionsPage(IMod mod) : base(mod) { }

        public bool PerformanceRendering { get; set; }

        public override void SetDefaults() => PerformanceRendering = false;

        public static void Add(IMod mod)
        {
            try
            {
                var page = new OptionsPage(mod); page.SetDefaults(); var manager = GameManager.instance.localizationManager; string name = nameof(PerformanceRendering);
                var words = new MemorySource(new Dictionary<string, string> { [page.GetSettingsLocaleID()] = "Instachange", [page.GetOptionLabelLocaleID(name)] = Catalog.kLines, [page.GetOptionDescLocaleID(name)] = Catalog.kLinesAbout });
                foreach (string locale in manager.GetSupportedLocales()) manager.AddSource(locale, words);
                page.RegisterInOptionsUI(); s_Page = page; AssetDatabase.global.LoadSettings("Instachange", page, new OptionsPage(mod));
            }
            catch (Exception e) { Mod.log.Warn("No page in the game's options: " + e); }
        }

        public static void Remove() { s_Page?.UnregisterInOptionsUI(); s_Page = null; }
    }
}
