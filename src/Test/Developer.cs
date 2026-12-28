using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Colossal.IO.AssetDatabase;
using Game;
using Game.SceneFlow;
using Game.Settings;
using Game.UI;
using Game.UI.Localization;

namespace Instachange
{
    // The buttons of the automatic tests below "Developer tools" on the mod's page in the options. Like all of this folder only in a build with GameTest.

    public sealed partial class OptionsPage
    {
        /// <summary>The game shows a property that can only be set as a button.</summary>
        [SettingsUIButton, SettingsUIHideByCondition(typeof(OptionsPage), nameof(DeveloperTools), true), SettingsUIDisableByCondition(typeof(OptionsPage), nameof(NothingNew))]
        public bool TestRelease { set { if (DeveloperTools) TestSystem.Press(TestSystem.Kind.Release); } }

        [SettingsUIButton, SettingsUIHideByCondition(typeof(OptionsPage), nameof(DeveloperTools), true), SettingsUIDisableByCondition(typeof(OptionsPage), nameof(Busy))]
        public bool TestPublish { set { if (DeveloperTools) TestSystem.Press(TestSystem.Kind.Publish); } }

        private static bool NothingNew() => TestSystem.Running || TestSystem.Fresh == null;
        private static bool Busy() => TestSystem.Running;

        partial void MoreWords(Dictionary<string, string> words)
        {
            words[GetOptionDescLocaleID(nameof(DeveloperTools))] = Catalog.kDeveloperAbout + " In this build also two buttons that let the mod test itself.";
            words[GetOptionLabelLocaleID(nameof(TestRelease))] = "Release candidate test" + TestSystem.Beside_(TestSystem.Kind.Release);
            words[GetOptionDescLocaleID(nameof(TestRelease))] = TestSystem.Fresh == null ? "Nothing is listed as new in this build, so there is nothing to test." : $"Tests only what is new since {TestSystem.Fresh.since}: {TestSystem.Fresh.Words}. Uses a new test city and asks before it starts.";
            words[GetOptionLabelLocaleID(nameof(TestPublish))] = "Before publishing test" + TestSystem.Beside_(TestSystem.Kind.Publish);
            words[GetOptionDescLocaleID(nameof(TestPublish))] = "Tests what came since the last published version, and one of each kind of the rest, in a new test city. With Traffic and Traffic Manager switched off in your playset it runs only the short part without them. It asks before it starts.";
        }
    }

    public partial class TestSystem
    {
        private const string kTitle = "Automatic test";
        internal enum Kind { Release, Publish }
        private static bool s_Pressed;
        private static Kind s_Kind;
        private static TestSystem s_Here;
        private static News s_New;
        private static bool s_Read;

        /// <summary>What is new in this build, or null when nothing is listed.</summary>
        internal static News Fresh
        {
            get
            {
                if (s_Read) return s_New; s_Read = true;
                try { string beside = Beside(), file = beside == null ? null : Path.Combine(beside, News.kFile); if (file != null && File.Exists(file)) s_New = News.Read(File.ReadAllText(file)); if (s_New?.all.Count == 0) s_New = null; } catch (Exception e) { Mod.log.Warn("Test, what is new: " + e.Message); }
                return s_New;
            }
        }

        private static Order Of(Kind kind, string results, bool without = false) => kind == Kind.Publish ? Order.Publish(results, without) : Fresh == null ? null : Order.Release(Fresh, results);
        /// <summary>The time it takes, for the name of its button.</summary>
        internal static string Beside_(Kind kind) { try { var o = Of(kind, null); return o == null ? "" : $" ({s_Here.Takes(o)}{(kind == Kind.Publish ? ", without the traffic mods " + s_Here.Takes(Of(kind, null, true)) : "")})"; } catch (Exception e) { Mod.log.Warn("Test, its time: " + e.Message); return ""; } }

        internal static bool Running { get => TuneSystem.Usual; private set => TuneSystem.Usual = value; }
        internal static void Press(Kind kind) { s_Kind = kind; s_Pressed = true; }

        /// <summary>The folder of the DLL, or null.</summary>
        internal static string Beside()
        {
            foreach (var asset in AssetDatabase.global.GetAssets<ExecutableAsset>()) if (asset.assembly == typeof(Mod).Assembly && !string.IsNullOrEmpty(asset.path)) return Path.GetDirectoryName(asset.path);
            return null;
        }

        private static bool Ready => GameManager.instance is GameManager gm && !gm.isGameLoading && (gm.gameMode == GameMode.MainMenu || gm.gameMode == GameMode.Game && MainThreadSystem.InCity);

        private static readonly OtherMod[] s_Traffic = { OtherMod.Traffic, OtherMod.Manager };
        /// <summary>Which of the traffic mods were there when the game's menu first stood. One that the player switches on later runs only in part until the game starts again.</summary>
        private static List<OtherMod> s_AtStart;
        private static void Note() { if (s_AtStart == null && Ready) s_AtStart = s_Traffic.Where(m => m.There).ToList(); }

        /// <summary>Nothing happens before the answer. An open city is saved under a new name and then closed.</summary>
        private void Ask()
        {
            if (Running || !Ready) return; if (s_Traffic.Any(m => m.There && !s_AtStart.Contains(m)))
            {
                GameManager.instance.userInterface.appBindings.ShowMessageDialog(new MessageDialog(LocalizedString.Value(kTitle), LocalizedString.Value("Start the game again first. Traffic or Traffic Manager was switched on while the game was running, and works fully only after a restart."), LocalizedString.Value("OK")), _ => { }); return;
            }
            m_Beside = Beside(); bool city = GameManager.instance.gameMode == GameMode.Game;
            var order = Of(s_Kind, Folder(), !OtherMod.Traffic.There && !OtherMod.Manager.There); if (order == null) return; string takes = Takes(order);
            string text = (city ? "The open city is first saved under a new name, then closed. Nothing else in it changes.\n\n" : "") + (order.news != null ? $"The test covers only what is new since {order.news.since}: {order.news.Words}. " + (OtherMod.Traffic.There || OtherMod.Manager.There ? "" : "Traffic and Traffic Manager are off. ") : order.without ? $"Short test, {takes}: Traffic and Traffic Manager are off. For the full test, switch both on and start the game again.\n\n" : $"Full test, {takes}. It covers what came since the last published version, and one of each kind of the rest. ") + $"It opens a new city and takes {takes}. Leave the game window open meanwhile. The End key stops the test, and what it has found is kept. It leaves a few saves named “Instachange test” behind.";
            GameManager.instance.userInterface.appBindings.ShowConfirmationDialog(new ConfirmationDialog(LocalizedString.Value(kTitle), LocalizedString.Value(text), LocalizedString.Value(city ? "Save and start" : "Start"), LocalizedString.Value("Cancel")), answer =>
            {
                if (answer != 0 || !Ready || m_Order != null || city != (GameManager.instance.gameMode == GameMode.Game)) return;
                Running = true; m_Order = order; m_To = null; m_City = -1; m_CaseDepth = -1; m_Loading = m_HasField = m_HasHill = false; m_FieldLand = m_HillLand = null; m_Backs = 0; m_Shots = 0; m_Run.Clear(); m_Run.Push(FromHere(city)); Mod.log.Info("Test: started with the button");
            });
        }

        /// <summary>Where the results go: the file selftest-folder.txt beside the DLL can name a folder. Without it the mod's own is taken.</summary>
        private string Folder()
        {
            try { string file = m_Beside == null ? null : Path.Combine(m_Beside, "selftest-folder.txt"); string s = file != null && File.Exists(file) ? File.ReadAllText(file).Trim() : ""; return s.Length > 0 ? s : null; } catch (IOException) { return null; }
        }

        private IEnumerator FromHere(bool city)
        {
            if (city)
            {
                var saving = m_Clean.KeepBeforeTest(); yield return Until(() => saving.IsCompleted, 300);
                if (!saving.IsCompleted || saving.IsFaulted || !saving.Result) { Stop("The open city could not be saved, so the test did not start and the city is as it was"); yield break; }
            }
            yield return All();
        }

        /// <summary>Goes back to the main menu when the test city is still open, and says what came of the test.</summary>
        private async void Say(string why, bool open)
        {
            try
            {
                string text = why + "." + (m_To == null ? "" : $"\n\n{m_To.Line}.\n\nResults: {m_To.folder}"); if (open) await GameManager.instance.MainMenu();
                GameManager.instance.userInterface.appBindings.ShowMessageDialog(new MessageDialog(LocalizedString.Value(kTitle), LocalizedString.Value(text), LocalizedString.Value("OK")), _ => { });
            }
            catch (Exception e) { Mod.log.Warn("Test, back to the menu: " + e); }
            finally { Running = false; }
        }
    }
}
