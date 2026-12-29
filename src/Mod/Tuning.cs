using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Colossal.UI.Binding;
using Game;
using Game.SceneFlow;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Instachange
{
    /// <summary>
    /// The window that sets the values of Calm while one plays (owner, 27 December 2026). It stands beside the map while the tool is in the hand and "Developer tools" and "Tuning window" are ticked in the options. The window itself is tune.js.
    /// The values are kept with the settings. An automatic test runs with the usual ones, whatever is set here.
    /// </summary>
    public partial class TuneSystem : GameSystemBase
    {
        private const float kEvery = 0.25f;
        private static readonly (string name, string label, string about)[] s_Ticks =
        {
            ("turns", "Calm right turns", "Right turns follow the roads they join while you pull. Off: they are laid anew with every step."),
            ("stays", "Keep the shape", "What you pulled stays as it is when you let go. Off: it can settle into a gentler shape."),
            ("quick", "Quick pulls", "A pull keeps up with a quick mouse. Off: it first makes room for places the mouse has already left."),
            ("outline", "Outline at the mouse", "The ramp you pull follows the mouse at once as an outline. The solved shape comes after it."),
            ("glide", "Gliding highway ends", "Highway ends glide when they have to move far. Off: they jump."),
            ("inside", "Outer ramps inside loops", "An outer ramp you pull inward goes inside the loop. Off: it stays outside."),
            ("short", "Short road ends", "Highways end right after the last ramp, also on a bridge. Off: they go on until both directions are level, as before.")
        };

        /// <summary>An automatic test runs, so the usual values count. Only a build with GameTest has such a test.</summary>
        internal static bool Usual { get; set; }

        private InterchangeTool m_Tool;
        private float m_At;
        /// <summary>there: the window is in the page. bound: it can answer.</summary>
        private bool m_There, m_Bound, m_Shown, m_Off;
        /// <summary>The usual values count: a test runs, or the player has "Developer tools" off. What was set comes back with them.</summary>
        private bool? m_Plain;

        protected override void OnCreate() { base.OnCreate(); m_Tool = World.GetOrCreateSystemManaged<InterchangeTool>(); }

        protected override void OnUpdate()
        {
            if (m_Off) return;
            bool plain = Usual || !OptionsPage.Develops; if (plain != m_Plain) { m_Plain = plain; if (plain) { Calm.Reset(); Like(); } else Read(OptionsPage.Tuned); }
            bool shows = !plain && m_Tool.Active && OptionsPage.Tunes; if (!shows && !m_Shown) return; float now = UnityEngine.Time.realtimeSinceStartup; if (shows == m_Shown && now - m_At < kEvery) return; m_At = now;
            try
            {
                var ui = GameManager.instance.userInterface;
                if (!m_Bound) { m_Bound = true; ui.bindings.AddBinding(new TriggerBinding<string, double>("instachange", "tune", Set)); }
                // The page may have been loaded anew. Then the window is not there, and is put in again.
                if (shows && !m_There) ui.view.View.ExecuteScript(Text()); m_Shown = shows; m_There = false;
                ui.view.View.ExecuteScript("if(window.instachangeTune&&window.instachangeTune(" + State(shows) + "))engine.trigger('instachange.tune','there',1);");
            }
            catch (Exception e) { m_Off = true; Mod.log.Warn("Tuning window: " + e); }
        }

        private static string Text() { using (var r = new StreamReader(typeof(TuneSystem).Assembly.GetManifestResourceStream("tune.js"))) return r.ReadToEnd(); }

        private static bool On(string tick) => tick == "turns" ? Calm.s_Turns : tick == "stays" ? Calm.s_Stays : tick == "quick" ? Calm.s_Quick : tick == "outline" ? Calm.s_Outline : tick == "inside" ? Calm.s_Inside : tick == "short" ? Calm.s_Short : Calm.s_Glide;

        internal static string State(bool shown)
        {
            string say(double v, string form, string unit) => v.ToString(form, CultureInfo.InvariantCulture) + " " + unit;
            return new JObject
            {
                ["shown"] = shown, ["live"] = new JObject { ["answer"] = say(Calm.Live.answer, "0.00", "s"), ["behind"] = say(Calm.Live.behind, "0", "m"), ["jump"] = say(Calm.Live.jump, "0", "m"), ["after"] = say(Calm.Live.after, "0.00", "s") },
                ["tunes"] = new JArray(Calm.All.Select(t => new JObject { ["name"] = t.name, ["label"] = t.label, ["about"] = t.about, ["unit"] = t.unit, ["least"] = t.least, ["most"] = t.most, ["step"] = t.step, ["usual"] = t.usual, ["value"] = t.value })),
#if OLDER
                ["likes"] = new JArray(Older.Names), ["like"] = (int)Calm.s_Like, ["likeSaid"] = Older.Said,
#endif
                ["ticks"] = new JArray(s_Ticks.Select(t => new JObject { ["name"] = t.name, ["label"] = t.label, ["about"] = t.about, ["on"] = On(t.name) }))
            }.ToString(Formatting.None);
        }

        private void Set(string name, double value)
        {
            switch (name)
            {
                case "there": m_There = true; return;
                case "close": OptionsPage.CloseTuning(); return;
                case "copy": UnityEngine.GUIUtility.systemCopyBuffer = Calm.Copy(); Mod.log.Info(Calm.Copy()); return;
                case "reset": Calm.Reset(); m_At = 0; Done(); return;
#if OLDER
                case "like": var was = Calm.s_Like; Older.Use((Calm.Like)(int)value); if (Calm.s_Like != was) m_Tool.Compare(was == Calm.Like.First || Calm.s_Like == Calm.Like.First); m_At = 0; Mod.log.Info(Calm.Copy()); return;
#endif
                case "done": Done(); return; // a slider was let go: what is set from now on stands in the log, and is kept
                default: bool ends = Calm.s_Short; Put(name, value); if (Calm.s_Short != ends) m_Tool.EndsAnew(); return;
            }
        }
        /// <summary>A test runs with today's solver. It is not kept with the settings either, so the game always starts with it.</summary>
        private static void Like()
        {
#if OLDER
            Older.Use(Calm.Like.Now);
#endif
        }
        private static void Done() { Mod.log.Info(Calm.Copy()); OptionsPage.Tuned = Write(); }

        private static void Put(string name, double value)
        {
            bool on = value > 0.5; if (name == "turns") Calm.s_Turns = on; else if (name == "stays") Calm.s_Stays = on; else if (name == "glide") Calm.s_Glide = on; else if (name == "quick") Calm.s_Quick = on; else if (name == "outline") Calm.s_Outline = on; else if (name == "inside") Calm.s_Inside = on; else if (name == "short") Calm.s_Short = on; else { var t = Calm.All.FirstOrDefault(x => x.name == name); if (t != null) t.value = value; }
        }

        /// <summary>The values that are not the usual ones, for the log.</summary>
        internal static string Values => Write() is var w && w == "" ? "usual values" : w;
        /// <summary>What differs from the usual, as it is kept with the settings: "ask=0.1;glide=0".</summary>
        internal static string Write() => string.Join(";", Calm.All.Where(t => !t.Usual).Select(t => t.name + "=" + t.value.ToString(CultureInfo.InvariantCulture)).Concat(s_Ticks.Where(t => !On(t.name)).Select(t => t.name + "=0")));
        internal static void Read(string kept)
        {
            Calm.Reset(); foreach (string one in (kept ?? "").Split(';')) { int at = one.IndexOf('='); if (at > 0 && double.TryParse(one.Substring(at + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) Put(one.Substring(0, at), v); }
        }
    }
}
