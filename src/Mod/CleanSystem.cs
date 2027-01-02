using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Colossal;
using Colossal.IO.AssetDatabase;
using Game;
using Game.Assets;
using Game.City;
using Game.SceneFlow;
using Game.UI;
using Game.UI.Localization;
using Game.UI.Menu;
using UnityEngine;

namespace Instachange
{
    /// <summary>
    /// Cleans up the traffic rules of interchanges that are in the city already. The order never changes: the player is warned and says yes, the city is saved under a name of its own,
    /// and only when the game says that the save is there the first junction is touched. SaveLimit says when no new save is made; then the question says so. Runs while the game is paused too.
    /// </summary>
    public partial class CleanSystem : GameSystemBase
    {
        /// <summary>How many interchanges are worked on at a time, so that a large city doesn't stand still.</summary>
        private const int kAtOnce = 4;

        internal enum Stage { Idle, Looking, Asking, Saving, Working }

        private RulesSystem m_Rules;
        private Task<List<Existing>> m_Search;
        private volatile bool m_Stop;
        private Task<bool> m_Save;
        private string m_SaveName;
        private readonly SaveLimit m_Limit = new SaveLimit();
        private SaveLimit.Way m_Way;
        private double m_SaveFrom;
        private bool m_Tidy, m_Realistic, m_Whole;
        private int m_City, m_Answer = -1, m_Question, m_Running, m_Total;
        private readonly Queue<Existing> m_Open = new Queue<Existing>();

        internal Stage Now { get; private set; }
        /// <summary>Junctions that got rules, those that had some and stay, and those that are no longer as they were found.</summary>
        internal int Cleaned { get; private set; }
        internal int Kept { get; private set; }
        internal int Missed { get; private set; }
        /// <summary>What came of the last time, as the name of a text, or null.</summary>
        internal string Result { get; private set; }
        internal int Percent => m_Total == 0 ? 0 : 100 * (m_Total - m_Open.Count - m_Running) / m_Total;

        protected override void OnCreate() { base.OnCreate(); m_Rules = World.GetOrCreateSystemManaged<RulesSystem>(); }

        /// <summary>The tool begins anew. A question that is still open counts as no.</summary>
        internal void Forget() { if (Now == Stage.Asking) End(null); else if (Now == Stage.Idle) Result = null; }

        /// <summary>Asks the player whether these interchanges should be cleaned up, or all of the city when there is none given.</summary>
        internal void Begin(Existing one, bool tidy, bool realistic)
        {
            if (Now != Stage.Idle) return; if (!tidy && !realistic) { Result = "CLEAN_OFF"; return; }
            m_Tidy = tidy; m_Realistic = realistic; m_Whole = one == null; m_City = MainThreadSystem.Number; Result = null; m_Open.Clear();
            if (one != null) { m_Open.Enqueue(one); Ask(); return; }
            m_Stop = false; var streets = new Streets(new City(MainThreadSystem.Instance), true); m_Search = Task.Run(() => Existing.All(streets, () => m_Stop)); Now = Stage.Looking; // the city is read here, and looked through beside the game
        }

        protected override void OnUpdate()
        {
            if (Now == Stage.Idle) return;
            try { if (m_City != MainThreadSystem.Number || !MainThreadSystem.InCity) End(null); else Step(); } catch (Exception e) { Mod.log.Error(e, "clean-up"); End("fault"); }
        }

        private void End(string result)
        {
            m_Stop = true; m_Search = null; m_Save = null; m_Answer = -1; m_Open.Clear(); m_Running = 0; Now = Stage.Idle; Result = result;
        }

        private void Step()
        {
            switch (Now)
            {
                case Stage.Looking:
                    if (!m_Search.IsCompleted) return; foreach (var e in m_Search.GetAwaiter().GetResult()) m_Open.Enqueue(e); m_Search = null; if (m_Open.Count == 0) End("CLEAN_NONE"); else Ask(); return;
                case Stage.Asking:
                    if (m_Answer < 0) return; if (m_Answer != 0) { End("CLEAN_CANCELLED"); return; }
                    if (m_Way != SaveLimit.Way.Save) { Mod.log.Info(m_Way == SaveLimit.Way.Kept ? "Clean-up: the last save is new enough" : "Clean-up: without a save, as set in the options"); Work(); return; }
                    m_SaveFrom = Clock; m_SaveName = SaveName(); Mod.log.Info("Clean-up: saving the city first"); m_Save = Save(m_SaveName); Now = Stage.Saving; return;
                case Stage.Saving:
                    if (!m_Save.IsCompleted) return; if (!m_Save.GetAwaiter().GetResult()) { Mod.log.Warn("The city was not saved, so nothing was cleaned up."); End("CLEAN_UNSAVED"); return; }
                    m_Limit.Saved(m_City, m_SaveFrom, m_SaveName); Work(); return;
                case Stage.Working:
                    while (m_Running < kAtOnce && m_Open.Count > 0) { var e = m_Open.Dequeue(); int city = m_City; m_Running++; m_Rules.Clean(e.plan, e.rules, m_Realistic, m_Tidy, (cleaned, kept, missed) => { if (city != m_City || Now != Stage.Working) return; m_Running--; Cleaned += cleaned; Kept += kept; Missed += missed; }); }
                    if (m_Running > 0 || m_Open.Count > 0) return; Mod.log.Info($"Clean-up: {m_Total} interchanges, {Cleaned} junctions cleaned up, {Kept} had rules already, {Missed} could not be read"); End(Cleaned + Kept + Missed == 0 ? "CLEAN_RIGHT" : "CLEAN_DONE"); return;
            }
        }

        private void Work() { m_Total = m_Open.Count; m_Running = Cleaned = Kept = Missed = 0; Now = Stage.Working; }

        // ---- the warning ----

        private static LocalizedString Say(string id, params string[] with)
        {
            var args = new Dictionary<string, ILocElement>(); for (int i = 0; i < with.Length; i += 2) args[with[i]] = LocalizedString.Value(with[i + 1]); return new LocalizedString($"{Catalog.kText}[{id}]", null, args);
        }

        /// <summary>For the test in the game, which answers by itself: the game's window can't be closed by a script and would cover its pictures. Other builds have no such part.</summary>
        partial void Silent(ref bool silent);

        private void Ask()
        {
            Now = Stage.Asking; m_Answer = -1; m_Way = m_Limit.Choose(OptionsPage.Saves, OptionsPage.SaveMinutes, m_City, Clock, There); bool silent = false; Silent(ref silent); if (silent) return; int question = ++m_Question, junctions = m_Open.Sum(e => e.junctions.Count);
            GameManager.instance.userInterface.appBindings.ShowConfirmationDialog(new ConfirmationDialog(Say("CLEAN"), Say(SaveLimit.Question(m_Way, m_Whole), "N", junctions.ToString(), "M", m_Open.Count.ToString(), "T", m_Way == SaveLimit.Way.Kept ? m_Limit.Age(Clock).ToString() : ""), Say(SaveLimit.Button(m_Way)), Say("CANCEL")), answer => { if (question == m_Question && Now == Stage.Asking) m_Answer = answer; });
        }

        // ---- the save ----

        /// <summary>Seconds, also while the game is paused.</summary>
        private static double Clock => UnityEngine.Time.realtimeSinceStartupAsDouble;

        private static bool There(string name) => AssetDatabase.user.GetAssets<SaveGameMetadata>().Any(m => m.isValidSaveGame && m.target != null && m.target.displayName == name);

        /// <summary>A name that no other save has, so it replaces nothing.</summary>
        private string SaveName(string before = "clean-up")
        {
            string city = World.GetOrCreateSystemManaged<CityConfigurationSystem>().cityName; var plain = new StringBuilder(); foreach (char c in city ?? "") plain.Append(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' ? c : ' ');
            string name = plain.ToString().Trim(); return $"{(name.Length == 0 ? "City" : name)} before {before} {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
        }

        /// <summary>As the game's autosave does it, but as a normal save: the game deletes its oldest autosaves. The game's queue keeps it apart from any other save.</summary>
        private Task<bool> Save(string name)
        {
            var done = new TaskCompletionSource<bool>(); // the queue answers at once when another save is running
            TaskManager.instance.EnqueueTask("SaveLoadGame", async () =>
            {
                bool saved = false; RenderTexture preview = null;
                try
                {
                    preview = ScreenCaptureHelper.CreateRenderTarget("PreviewSaveGame-Instachange", 680, 383); ScreenCaptureHelper.CaptureScreenshot(Camera.main, preview, new MenuHelpers.SaveGamePreviewSettings());
                    saved = await GameManager.instance.Save(name, World.GetOrCreateSystemManaged<MenuUISystem>().GetSaveInfo(autoSave: false), AssetDatabase.user, preview);
                }
                catch (Exception e) { Mod.log.Error(e, "saving before the clean-up"); }
                finally { if (preview != null) UnityEngine.Object.Destroy(preview); done.TrySetResult(saved); }
            });
            return done.Task;
        }
    }
}
