using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Instachange
{
    /// <summary>
    /// Where the search for a square of the Spiral begins on each highway: the radius of its circles and the layout (spiral_shape) that it came to there on free, level land. The icon shows the one of 3+3 lanes, which often fits nowhere near on
    /// another highway: then the first click took up to 9 s and sometimes found nothing (1 January 2027). Each is only tried first, and checked like any other. Stage's "the first click on a square of the Spiral" says when one is out of date.
    /// </summary>
    internal static class SpiralShapes
    {
        /// <summary>By road, then by the number of legs and the place of the first one. "flip": flipped, where that needs other circles, because the pillars stand elsewhere then.</summary>
        private static readonly Dictionary<string, Dictionary<string, double[]>> s_All = new Dictionary<string, Dictionary<string, double[]>>
        {
            { "Highway Twoway - 2 lanes", new Dictionary<string, double[]> { { "3 270", new double[] { 80, 8800423 } }, { "1 450", new double[] { 86.352, 8808801 } }, { "4 270", new double[] { 80, 8800423 } }, { "6 270", new double[] { 80, 8835623 } }, { "3 340", new double[] { 99.025, 8800094 } }, { "3 630", new double[] { 80, 8941226 } } } },
            { "Highway Twoway - 3 lanes", new Dictionary<string, double[]> { { "3 270", new double[] { 80, 8835430 } }, { "1 450", new double[] { 86.352, 8800001 } }, { "4 270", new double[] { 80, 8835430 } }, { "6 270", new double[] { 80, 8871022 } }, { "3 340", new double[] { 99.025, 8800089 } }, { "3 630", new double[] { 80, 8976231 } } } },
            { "Highway Twoway - 4 lanes", new Dictionary<string, double[]> { { "3 270", new double[] { 80, 8800230 } }, { "1 450", new double[] { 86.352, 8808801 } }, { "4 270", new double[] { 80, 8800230 } }, { "6 270", new double[] { 80, 8848636 } }, { "3 340", new double[] { 89.025, 8808820 } }, { "3 630", new double[] { 80, 8844224 } } } },
            { "Highway Twoway Asymmetric - 1+3 lanes", new Dictionary<string, double[]> { { "3 270", new double[] { 80, 8879429 } }, { "1 450", new double[] { 86.352, 8800001 } }, { "4 270", new double[] { 80, 8879429 } }, { "6 270", new double[] { 80, 8888221 } }, { "3 340", new double[] { 89.025, 8800106 } }, { "3 630", new double[] { 80, 9042229 } } } },
            { "Highway Twoway Asymmetric - 2+3 lanes", new Dictionary<string, double[]> { { "3 270", new double[] { 80, 8809029 } }, { "1 450", new double[] { 86.352, 8808801 } }, { "4 270", new double[] { 80, 8809029 } }, { "6 270", new double[] { 80, 8835432 } }, { "3 340", new double[] { 99.025, 8800108 } }, { "3 630", new double[] { 80, 8848425 } } } },
            { "Highway Oneway - 2 lanes", new Dictionary<string, double[]> { { "3 270", new double[] { 80, 4612 } }, { "1 450", new double[] { 86.352, 8803 } }, { "4 270", new double[] { 80, 3529012 } }, { "6 270", new double[] { 80, 79420 } }, { "3 340", new double[] { 89.025, 7040015 } }, { "3 630", new double[] { 80, 44213 } } } },
            { "Highway Oneway - 3 lanes", new Dictionary<string, double[]> { { "3 270", new double[] { 80, 4612 } }, { "1 450", new double[] { 86.352, 8803 } }, { "4 270", new double[] { 80, 9012 } }, { "6 270", new double[] { 80, 9020 } }, { "3 340", new double[] { 89.025, 5280014 } }, { "3 630", new double[] { 80, 44213 } } } },
            { "Highway Oneway - 4 lanes", new Dictionary<string, double[]> { { "3 270", new double[] { 80, 10416 } }, { "1 450", new double[] { 86.352, 8806 } }, { "4 270", new double[] { 80, 11215 } }, { "6 270", new double[] { 80, 11214 } }, { "3 340", new double[] { 89.025, 5282216 } }, { "3 630", new double[] { 80, 44216 } }, { "flip 6 270", new double[] { 100, 13230 } } } },
            { "Highway Oneway - 5 lanes", new Dictionary<string, double[]> { { "3 270", new double[] { 80, 13415 } }, { "1 450", new double[] { 86.352, 1771008 } }, { "4 270", new double[] { 80, 13415 } }, { "6 270", new double[] { 80, 11213 } }, { "3 340", new double[] { 89.025, 5284416 } }, { "3 630", new double[] { 80, 66215 } }, { "flip 6 270", new double[] { 120, 13231 } }, { "flip 3 630", new double[] { 95, 66011 } } } },
        };

        /// <summary>The shape of an icon as it is on the highway of a question, or the same one where that isn't known.</summary>
        internal static JObject On(JObject question, JObject icon)
        {
            if ((string)icon?["type"] != RampSolver.Spiral.kName || !(question["prefab"] is JValue road) || (string)road == null || !s_All.TryGetValue((string)road, out var squares) || !(icon["settings_used"] is JObject used)) return icon;
            string key = Key((double?)used[RampSolver.Spiral.kLegs], (double?)used[RampSolver.Spiral.kPhase + 1]); if (!((bool?)question["flip"] == true && squares.TryGetValue("flip " + key, out var at)) && !squares.TryGetValue(key, out at)) return icon;
            var r = (JObject)icon.DeepClone(); r["settings_used"][RampSolver.Spiral.kRadius] = at[0]; r["settings_used"][RampSolver.Spiral.kShape] = at[1]; return r;
        }
        private static string Key(double? legs, double? first) => FormattableString.Invariant($"{legs:0} {first:0}");
        /// <summary>The radius and the layout for a square on a highway, or null without any. For the checks.</summary>
        internal static double[] Of(string road, double legs, double first) => s_All.TryGetValue(road, out var squares) && squares.TryGetValue(Key(legs, first), out var at) ? at : null;
    }
}
