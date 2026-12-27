using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// One pull as it was in the game, to pull it again outside with another solver (owner, 27 December 2026: "we need more in game data"): the way of the mouse, each question to the solver, each shape that was drawn, everything the player had set, and the heights of the land.
    /// Only in a build with GameTest. It holds the player's land, so it stays in a file on that computer and never goes into the repository. Knows nothing of the game.
    /// </summary>
    internal sealed class Reel
    {
        /// <summary>The heights are taken as the solver takes them, see Place.Land.</summary>
        public const double kCell = Place.kCell, kReach = Place.kReach; public const int kRows = 2 * (int)(kReach / kCell) + 1;
        private readonly JObject m_All; private readonly JArray m_Mouse = new JArray(), m_Asked = new JArray(), m_Drawn = new JArray(), m_Land = new JArray(); private readonly double m_From; private readonly V m_At; private double m_X = double.NaN, m_Z;

        public Reel(double now, Aim aim, Choice choice, Drawn plan, Drawn.Handle h, bool alone, V hand)
        {
            m_From = now; m_At = aim.at; m_All = new JObject
            {
                // Roads of the city are not in it, so an interchange that joins one can't be laid again as it was.
                ["reel"] = 1, ["type"] = plan.type, ["free"] = aim.Free, ["at"] = new JArray(aim.at.x, aim.at.z), ["shift"] = alone, ["knob"] = h.knob, ["track"] = h.track, ["point"] = new JArray(h.at.x, h.at.z), ["hand"] = new JArray(hand.x, hand.z), ["value"] = h.value,
                ["choice"] = Set(choice), ["used"] = JObject.FromObject(plan.used), ["swapped"] = plan.swapped == null ? null : new JArray(plan.swapped), ["values"] = Calm.Copy(), ["mouse"] = m_Mouse, ["asked"] = m_Asked, ["drawn"] = m_Drawn, ["land"] = m_Land
            };
        }

        /// <summary>
        /// A shape that the game refused, whatever was changed before (owner, 27 December 2026: "im getting a lot of failure for solutions i feel should work"): the last question, the roads as they were laid, and what the game marked.
        /// marks: the kind of each error and where it is. wrong: each road or thing that the game holds for wrong, whether it is of the plan or of the city, and where.
        /// </summary>
        public Reel(double now, Aim aim, Choice choice, Drawn plan, JObject question, IEnumerable<KeyValuePair<string, P>> marks, IEnumerable<KeyValuePair<string, P>> wrong)
        {
            Func<IEnumerable<KeyValuePair<string, P>>, JArray> places = all => new JArray(all.Select(x => new JArray(x.Key, Math.Round(x.Value.x, 2), Math.Round(x.Value.y, 2), Math.Round(x.Value.z, 2))));
            m_From = now; m_At = aim.at; m_All = new JObject
            {
                ["reel"] = 1, ["type"] = plan.type, ["free"] = aim.Free, ["at"] = new JArray(aim.at.x, aim.at.z), ["choice"] = Set(choice), ["used"] = JObject.FromObject(plan.used), ["swapped"] = plan.swapped == null ? null : new JArray(plan.swapped), ["values"] = Calm.Copy(),
                ["marks"] = places(marks), ["wrong"] = places(wrong), ["asked"] = m_Asked, ["land"] = m_Land,
                ["roads"] = new JArray(plan.roads.Select(r => new JObject { ["prefab"] = r.prefab, ["track"] = r.track, ["from"] = r.from, ["to"] = r.to, ["curve"] = new JArray(r.curve.SelectMany(c => new[] { c.x, c.y, c.z }).Select(v => Math.Round(v, 2))) }))
            };
            if (question != null) Asked(now, question);
        }

        private double Since(double now) => Math.Round(now - m_From, 3);
        public void Mouse(double now, V hand) { double x = Math.Round(hand.x, 2), z = Math.Round(hand.z, 2); if (x == m_X && z == m_Z) return; m_X = x; m_Z = z; m_Mouse.Add(new JArray(Since(now), x, z)); }
        public void Asked(double now, JObject question) => m_Asked.Add(new JObject { ["t"] = Since(now), ["q"] = question.DeepClone() });
        public void Drew(double now, Drawn plan) => m_Drawn.Add(new JObject { ["t"] = Since(now), ["used"] = JObject.FromObject(plan.used), ["red"] = plan.Broken });
        public void LetGo(double now) => m_All["let_go"] = Since(now);

        /// <summary>Takes the next rows of the land, a few in each frame. True once it has all.</summary>
        public bool Land(ICity city, int rows)
        {
            int m = kRows / 2; for (; rows > 0 && m_Land.Count < kRows; rows--) { int i = m_Land.Count; m_Land.Add(string.Join(" ", Enumerable.Range(0, kRows).Select(k => { var p = m_At + new V((i - m) * kCell, (k - m) * kCell); return (city.Water(p) is double w ? w + 3 : city.Ground(p)).ToString("0.00", CultureInfo.InvariantCulture); }))); }
            return m_Land.Count >= kRows;
        }

        /// <summary>The whole of it. line: what the log says about the pull.</summary>
        public JObject Done(string line) { m_All["line"] = line; return m_All; }

        // ---- to pull it again ----

        /// <summary>The heights around the place, between those that were taken. Beyond them it goes on level.</summary>
        public static Func<V, double> Ground(JObject reel)
        {
            var at = new V((double)reel["at"][0], (double)reel["at"][1]); var y = reel["land"].Select(r => ((string)r).Split(' ').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray()).ToArray(); int m = kRows / 2; Func<double, double> held = v => Math.Max(0, Math.Min(2 * m - 1e-6, v));
            return p => { double x = held((p.x - at.x) / kCell + m), z = held((p.z - at.z) / kCell + m); int i = (int)x, k = (int)z; x -= i; z -= k; return (y[i][k] * (1 - x) + y[i + 1][k] * x) * (1 - z) + (y[i][k + 1] * (1 - x) + y[i + 1][k + 1] * x) * z; };
        }

        private static IEnumerable<FieldInfo> Fields => typeof(Choice).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(f => !Choice.Passing(f.Name));
        private static JObject Set(Choice c) { var r = new JObject(); foreach (var f in Fields) { object v = f.GetValue(c); r[f.Name] = v == null ? null : v is Recipe t ? t.name : JToken.FromObject(v); } return r; }
        /// <summary>Everything that the player had set. A field that this version doesn't have is left out, and one that is new stays as it begins.</summary>
        public static Choice Chosen(JObject reel)
        {
            var c = new Choice(); foreach (var f in Fields) if (reel["choice"][f.Name] is JToken v) f.SetValue(c, v.Type == JTokenType.Null ? null : f.FieldType == typeof(Recipe) ? Solver.Recipes.First(r => r.name == (string)v) : v.ToObject(f.FieldType)); return c;
        }
    }
}
