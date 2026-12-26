using System.Collections;
using Colossal.UI.Binding;
using Game.SceneFlow;
using Newtonsoft.Json;

namespace Instachange
{
    // The line on the screen that says how far the test is. It is made in the page of the game's panels by a script, so that nothing of it is in Instachange.mjs, which others get too.
    public partial class TestSystem
    {
        private const string kBanner = "instachange-test-progress";
        private Progress m_Progress;
        private float m_BannerAt;
        private bool m_NoBanner;
        /// <summary>The button "Next test" was pressed, and the case that ran then has been left.</summary>
        private bool m_Skip, m_Skipped, m_HasNext;

        /// <summary>Once a second. It lies under the clock's sign at the top, takes no clicks but for its button, and is not in the pictures.</summary>
        private void Banner()
        {
            if (m_NoBanner || Now - m_BannerAt < 1) return; m_BannerAt = Now; string part = "0", title = "Automatic test", time = "", now = "Loading the city", count = "";
            if (m_Progress != null) { double spent = m_CaseDepth >= 0 ? Now - m_CaseSince : 0; part = (m_Progress.Part(spent) * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); title = m_Progress.Title; time = m_Progress.Time(spent); now = m_Progress.Now; count = m_Progress.Count; }
            if (!m_HasNext) { m_HasNext = true; try { GameManager.instance.userInterface.bindings.AddBinding(new TriggerBinding("instachange", "testNext", () => { m_Skip = m_CaseDepth >= 0; m_BannerAt = 0; })); } catch (System.Exception e) { Mod.log.Warn("Test, its button: " + e.Message); } }
            m_NoBanner = !Script("(function(){var id='" + kBanner + @"',b=document.getElementById(id);
if(!b){b=document.createElement('div');b.id=id;b.style.cssText='position:absolute;top:46rem;left:50%;width:520rem;margin-left:-260rem;padding:7rem 14rem 9rem 14rem;box-sizing:border-box;border-radius:6rem;background-color:rgba(24,33,51,0.88);color:#ffffff;font-size:14rem;pointer-events:none;z-index:9999;display:flex;flex-direction:column;';
var row=function(){var r=document.createElement('div');r.style.cssText='display:flex;flex-direction:row;justify-content:space-between;pointer-events:none;white-space:nowrap;';for(var i=0;i<2;i++)r.appendChild(document.createElement('div'));b.appendChild(r);return r;};
row();var bar=document.createElement('div');bar.style.cssText='height:5rem;margin:6rem 0 6rem 0;border-radius:2.5rem;background-color:rgba(255,255,255,0.16);overflow:hidden;';var full=document.createElement('div');full.style.cssText='height:100%;width:0%;background-color:#4bc3f1;';bar.appendChild(full);b.appendChild(bar);
var low=row();low.style.fontSize='12rem';low.style.color='rgba(255,255,255,0.7)';low.children[0].style.cssText='max-width:290rem;overflow:hidden;text-overflow:ellipsis;';var next=document.createElement('div');next.textContent='Next test';next.style.cssText='position:absolute;top:0;left:100%;margin-left:6rem;padding:9rem 14rem;border-radius:6rem;background-color:rgba(24,33,51,0.88);color:#4bc3f1;font-size:14rem;white-space:nowrap;pointer-events:auto;cursor:pointer;';
next.onmouseenter=function(){next.style.backgroundColor='#4bc3f1';next.style.color='#ffffff';};next.onmouseleave=function(){next.style.backgroundColor='rgba(24,33,51,0.88)';next.style.color='#4bc3f1';};next.onclick=function(){engine.trigger('instachange.testNext');};b.appendChild(next);document.body.appendChild(b);}
b.children[3].style.display='" + (m_CaseDepth >= 0 ? "flex" : "none") + @"';
var c=b.children,set=function(e,t){if(e.textContent!==t)e.textContent=t;};set(c[0].children[0]," + JsonConvert.ToString(title) + ");set(c[0].children[1]," + JsonConvert.ToString(time) + ");c[1].children[0].style.width='" + part + "%';set(c[2].children[0]," + JsonConvert.ToString(now) + ");set(c[2].children[1]," + JsonConvert.ToString((count == "" ? "" : count + ". ") + "Press End to stop") + ");})();");
        }

        private string m_Covered;
        private bool m_Hears;

        /// <summary>Looks for a window of the game or of another mod that lies over the city, such as a question or a welcome. It is told once and left open: whoever plays closes it.</summary>
        private IEnumerator Windows()
        {
            if (!m_Hears) { m_Hears = true; try { GameManager.instance.userInterface.bindings.AddBinding(new TriggerBinding<string>("instachange", "testWindow", said => m_Covered = said)); } catch (System.Exception e) { Mod.log.Warn("Test, looking for windows: " + e.Message); } }
            string was = m_Covered; m_Covered = ""; Script(@"(function(){var all=document.querySelectorAll('[class*=""dialog""],[class*=""modal""],[class*=""popup""],[class*=""welcome""]'),w=window.innerWidth,h=window.innerHeight;
for(var i=0;i<all.length;i++){var r=all[i].getBoundingClientRect();if(r.width>w*0.15&&r.height>h*0.1&&r.left<w*0.6&&r.right>w*0.4&&r.top<h*0.7&&r.bottom>h*0.3){engine.trigger('instachange.testWindow',(''+all[i].textContent).substring(0,80));return;}}})();");
            yield return Frames(3); if (m_Covered != "" && m_Covered != was) m_To.Add("nothing covers the pictures", Results.kLook, "a window is open: " + m_Covered);
        }

        private void Hide(bool hidden) { if (!m_NoBanner) Script("(function(){var b=document.getElementById('" + kBanner + "');if(b)b.style.visibility='" + (hidden ? "hidden" : "visible") + "';})();"); }
        private void NoBanner() { Script("(function(){var b=document.getElementById('" + kBanner + "');if(b)b.parentNode.removeChild(b);})();"); m_Progress = null; m_NoBanner = false; m_BannerAt = 0; }
    }
}
