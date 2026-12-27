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
        [SettingsUIButton, SettingsUIHideByCondition(typeof(OptionsPage), nameof(DeveloperTools), true), SettingsUIDisableByCondition(typeof(OptionsPage), nameof(NothingNew))]
        public bool TestRelease { set { if (DeveloperTools) TestSystem.Press(TestSystem.Kind.Release); } }

        [SettingsUIButton, SettingsUIHideByCondition(typeof(OptionsPage), nameof(DeveloperTools), true), SettingsUIDisableByCondition(typeof(OptionsPage), nameof(Busy))]
        public bool TestPublish { set { if (DeveloperTools) TestSystem.Press(TestSystem.Kind.Publish); } }

        // The pieces of calm pulling: on, unless someone wants to feel what one of them does.
        [SettingsUIHideByCondition(typeof(OptionsPage), nameof(DeveloperTools), true)]
        public bool CalmTurns { get => Calm.s_Turns; set => Switch(ref Calm.s_Turns, value); }

        [SettingsUIHideByCondition(typeof(OptionsPage), nameof(DeveloperTools), true)]
        public bool ShapeStays { get => Calm.s_Stays; set => Switch(ref Calm.s_Stays, value); }

        [SettingsUIHideByCondition(typeof(OptionsPage), nameof(DeveloperTools), true)]
        public bool EndsGlide { get => Calm.s_Glide; set => Switch(ref Calm.s_Glide, value); }

        private static void Switch(ref bool piece, bool on) { if (piece == on) return; piece = on; Mod.log.Info("Pulling: " + Calm.Words); }

        private static bool NothingNew() => TestSystem.Running || TestSystem.Fresh == null;
        private static bool Busy() => TestSystem.Running;

        partial void MoreDefaults() { DeveloperTools = false; CalmTurns = ShapeStays = EndsGlide = true; }

        partial void MoreWords(Dictionary<string, string> words)
        {
            words[GetOptionLabelLocaleID(nameof(DeveloperTools))] = "Developer tools"; words[GetOptionDescLocaleID(nameof(DeveloperTools))] = "Shows two buttons that let Instachange test itself, and three switches for how pulling feels.";
            words[GetOptionLabelLocaleID(nameof(CalmTurns))] = "Calm right turns"; words[GetOptionDescLocaleID(nameof(CalmTurns))] = "Right turns follow the roads they join while you pull. Off: they are laid anew with every step.";
            words[GetOptionLabelLocaleID(nameof(ShapeStays))] = "Keep the shape"; words[GetOptionDescLocaleID(nameof(ShapeStays))] = "What you pulled stays as it is when you let go. Off: it can settle into a gentler shape.";
            words[GetOptionLabelLocaleID(nameof(EndsGlide))] = "Gliding highway ends"; words[GetOptionDescLocaleID(nameof(EndsGlide))] = "Highway ends glide when they have to move far. Off: they jump.";
            words[GetOptionLabelLocaleID(nameof(TestRelease))] = "Release candidate test" + TestSystem.Beside_(TestSystem.Kind.Release);
            words[GetOptionDescLocaleID(nameof(TestRelease))] = TestSystem.Fresh == null ? "Nothing is listed as new in this build, so there is nothing to test." : $"Tests only what is new since {TestSystem.Fresh.since}: {TestSystem.Fresh.Words}. Uses a new test city and asks before it starts.";
            words[GetOptionLabelLocaleID(nameof(TestPublish))] = "Before publishing test" + TestSystem.Beside_(TestSystem.Kind.Publish);
            words[GetOptionDescLocaleID(nameof(TestPublish))] = "Tests everything in a new test city. With Traffic and Traffic Manager switched off in your playset it runs only the short part without them. It asks before it starts.";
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
        internal static string Beside_(Kind kind) { try { var o = Of(kind, null); return o == null ? "" : $" ({s_Here.Takes(o)})"; } catch (Exception e) { Mod.log.Warn("Test, its time: " + e.Message); return ""; } }

        internal static bool Running { get; private set; }
        internal static void Press(Kind kind) { s_Kind = kind; s_Pressed = true; }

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
            if (Running || !Ready) return; m_Beside = Beside(); bool city = GameManager.instance.gameMode == GameMode.Game;
            var order = Of(s_Kind, Folder(), !OtherMod.Traffic.There && !OtherMod.Manager.There); if (order == null) return; string takes = Takes(order);
            string text = (city ? "The open city is first saved under a new name, then closed. Nothing else in it changes.\n\n" : "") + (order.news != null ? $"The test covers only what is new since {order.news.since}: {order.news.Words}. " : order.without ? "Traffic and Traffic Manager are off, so this is the short part without them. " : "The test covers everything. ") + $"It opens a new city and takes {takes}. Leave the game window open meanwhile. The End key stops the test, and what it has found is kept. It leaves a few saves named “Instachange test” behind.";
            GameManager.instance.userInterface.appBindings.ShowConfirmationDialog(new ConfirmationDialog(LocalizedString.Value(kTitle), LocalizedString.Value(text), LocalizedString.Value(city ? "Save and start" : "Start"), LocalizedString.Value("Cancel")), answer =>
            {
                if (answer != 0 || !Ready || m_Order != null || city != (GameManager.instance.gameMode == GameMode.Game)) return;
                Running = true; m_Order = order; m_To = null; m_City = -1; m_CaseDepth = -1; m_Loading = m_HasField = m_HasHill = false; m_Shots = 0; m_Run.Clear(); m_Run.Push(FromHere(city)); Mod.log.Info("Test: started with the button");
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
