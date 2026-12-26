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

        /// <summary>Once a second. It lies under the clock's sign at the top, takes no clicks, and is not in the pictures.</summary>
        private void Banner()
        {
            if (m_NoBanner || Now - m_BannerAt < 1) return; m_BannerAt = Now; string part = "0", title = "Automatic test", time = "", now = "Loading the city", count = "";
            if (m_Progress != null) { double spent = m_CaseDepth >= 0 ? Now - m_CaseSince : 0; part = (m_Progress.Part(spent) * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); title = m_Progress.Title; time = m_Progress.Time(spent); now = m_Progress.Now; count = m_Progress.Count; }
            m_NoBanner = !Script("(function(){var id='" + kBanner + @"',b=document.getElementById(id);
if(!b){b=document.createElement('div');b.id=id;b.style.cssText='position:absolute;top:46rem;left:50%;width:520rem;margin-left:-260rem;padding:7rem 14rem 9rem 14rem;box-sizing:border-box;border-radius:6rem;background-color:rgba(24,33,51,0.88);color:#ffffff;font-size:14rem;pointer-events:none;z-index:9999;display:flex;flex-direction:column;';
var row=function(){var r=document.createElement('div');r.style.cssText='display:flex;flex-direction:row;justify-content:space-between;pointer-events:none;white-space:nowrap;';for(var i=0;i<2;i++)r.appendChild(document.createElement('div'));b.appendChild(r);return r;};
row();var bar=document.createElement('div');bar.style.cssText='height:5rem;margin:6rem 0 6rem 0;border-radius:2.5rem;background-color:rgba(255,255,255,0.16);overflow:hidden;';var full=document.createElement('div');full.style.cssText='height:100%;width:0%;background-color:#4bc3f1;';bar.appendChild(full);b.appendChild(bar);
var low=row();low.style.fontSize='12rem';low.style.color='rgba(255,255,255,0.7)';low.children[0].style.cssText='max-width:290rem;overflow:hidden;text-overflow:ellipsis;';document.body.appendChild(b);}
var c=b.children,set=function(e,t){if(e.textContent!==t)e.textContent=t;};set(c[0].children[0]," + JsonConvert.ToString(title) + ");set(c[0].children[1]," + JsonConvert.ToString(time) + ");c[1].children[0].style.width='" + part + "%';set(c[2].children[0]," + JsonConvert.ToString(now) + ");set(c[2].children[1]," + JsonConvert.ToString((count == "" ? "" : count + ". ") + "Press End to stop") + ");})();");
        }

        private void Hide(bool hidden) { if (!m_NoBanner) Script("(function(){var b=document.getElementById('" + kBanner + "');if(b)b.style.visibility='" + (hidden ? "hidden" : "visible") + "';})();"); }
        private void NoBanner() { Script("(function(){var b=document.getElementById('" + kBanner + "');if(b)b.parentNode.removeChild(b);})();"); m_Progress = null; m_NoBanner = false; m_BannerAt = 0; }
    }
}
