using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Instachange;
using Newtonsoft.Json.Linq;
using static ApiTest;

/// <summary>
/// The game writes numbers with a point on its own thread, whatever the computer's language is. Another mod can ask from a thread of its own, where a computer set to German or
/// French writes "12,5". The reasons in an answer are read again by their numbers, so they have a point there too.
/// </summary>
internal static class CommaTest
{
    internal static void Run()
    {
        Test("numbers with a point on a thread that writes a comma", () =>
        {
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone(); comma.NumberFormat.NumberDecimalSeparator = ","; string text = null; Exception wrong = null;
            const string kQuestion = "{'junction':'road_crosses','at':[0,0],'heading_deg':0,'second_heading_deg':90,'type':'Partial cloverleaf A','settings':{'loop_radius':45.5,'least_loop_radius':120.5,'tries':20}}";
            var t = new Thread(() => { try { CultureInfo.CurrentCulture = comma; Solving.game = new FakeCity(); text = Api.Solve(kQuestion.Replace('\'', '"'), null, default).Result; } catch (Exception e) { wrong = e; } }); t.Start(); t.Join();
            Check(wrong == null, "asking: " + wrong); if (text == null) return; var r = JObject.Parse(text); string said = Said(r);
            Check(said.Contains("45.5") && said.Contains("120.5"), "the numbers of the reason: " + said); Check(!Regex.IsMatch(said, @"\d,\d"), "a number with a comma: " + said);
            var first = r["refused"].FirstOrDefault(); if (first == null) { Check(false, "no reason: " + text); return; }
            var why = Reason.Of((string)first["code"], first["type"] + ": " + first["text"], 0); Check(why.advice == "DO_TIGHT" && why.a == "loop_radius" && why.b == "least_loop_radius", $"the advice for it: {why.advice}, {why.a}, {why.b}");
        });
    }
}
