using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Colossal.IO.AssetDatabase;
using Game;
using Game.SceneFlow;
using Game.Settings;
using Game.UI;
using Game.UI.Localization;

namespace Instachange
{
    // The switch for developers on the mod's page in the options, and the button that it shows. Like all of this folder only in a build with GameTest.

    public sealed partial class OptionsPage
    {
        public bool DeveloperTools { get; set; }

        /// <summary>The game shows a property that can only be set as a button.</summary>
        [SettingsUIButton, SettingsUIHideByCondition(typeof(OptionsPage), nameof(DeveloperTools), true), SettingsUIDisableByCondition(typeof(OptionsPage), nameof(Busy))]
        public bool StartTest { set { if (DeveloperTools) TestSystem.Press(); } }

        private static bool Busy() => TestSystem.Running;

        partial void MoreDefaults() => DeveloperTools = false;

        partial void MoreWords(Dictionary<string, string> words)
        {
            words[GetOptionLabelLocaleID(nameof(DeveloperTools))] = "Developer tools"; words[GetOptionDescLocaleID(nameof(DeveloperTools))] = "Shows a button that lets Instachange test itself.";
            words[GetOptionLabelLocaleID(nameof(StartTest))] = "Run the automatic test";
            words[GetOptionDescLocaleID(nameof(StartTest))] = "Opens a new test city, builds interchanges there and compares them with their plans. It asks before it starts.";
        }
    }

    public partial class TestSystem
    {
        private const string kTitle = "Automatic test";
        private static bool s_Pressed;

        internal static bool Running { get; private set; }
        internal static void Press() => s_Pressed = true;

        /// <summary>The folder of the DLL, or null.</summary>
        private static string Beside()
        {
            foreach (var asset in AssetDatabase.global.GetAssets<ExecutableAsset>()) if (asset.assembly == typeof(Mod).Assembly && !string.IsNullOrEmpty(asset.path)) return Path.GetDirectoryName(asset.path);
            return null;
        }

        private static bool Ready => GameManager.instance is GameManager gm && !gm.isGameLoading && (gm.gameMode == GameMode.MainMenu || gm.gameMode == GameMode.Game && MainThreadSystem.InCity);

        /// <summary>Nothing happens before the answer. An open city is saved under a new name and then closed.</summary>
        private void Ask()
        {
            if (Running || !Ready) return; bool city = GameManager.instance.gameMode == GameMode.Game;
            string text = (city ? "The open city is first saved under a new name, then closed. Nothing else in it changes.\n\n" : "") + "The test opens a new city and takes over an hour. Leave the game window open meanwhile. The End key stops the test, and what it has found is kept. It leaves a few saves named “Instachange test” behind.";
            GameManager.instance.userInterface.appBindings.ShowConfirmationDialog(new ConfirmationDialog(LocalizedString.Value(kTitle), LocalizedString.Value(text), LocalizedString.Value(city ? "Save and start" : "Start"), LocalizedString.Value("Cancel")), answer =>
            {
                if (answer != 0 || !Ready || m_Order != null || city != (GameManager.instance.gameMode == GameMode.Game)) return;
                Running = true; m_Beside = Beside(); m_Order = Order.All(Folder()); m_To = null; m_City = -1; m_CaseDepth = -1; m_Loading = m_HasField = m_HasHill = false; m_Shots = 0; m_Run.Clear(); m_Run.Push(FromHere(city)); Mod.log.Info("Test: started with the button");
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
