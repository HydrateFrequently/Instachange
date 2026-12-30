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
        private readonly JObject m_All; private readonly JArray m_Mouse = new JArray(), m_Asked = new JArray(), m_Drawn = new JArray(), m_Land = new JArray(); private readonly double m_From; private readonly V m_At; private readonly HashSet<Id> m_Gone; private double m_X = double.NaN, m_Z; private JArray m_Steps; private JObject m_Set;

        public Reel(double now, Aim aim, Choice choice, Drawn plan, Drawn.Handle h, bool alone, V hand)
        {
            m_From = now; m_At = aim.at; m_Gone = new HashSet<Id>(plan.remove); m_All = new JObject
            {
                // Roads that it joins are not in it, so an interchange that joins one can't be laid again as it was. What lies nearby is, see Around.
                ["reel"] = 1, ["type"] = plan.type, ["free"] = aim.Free, ["at"] = new JArray(aim.at.x, aim.at.z), ["shift"] = alone, ["knob"] = h.knob, ["track"] = h.track, ["point"] = new JArray(h.at.x, h.at.z), ["hand"] = new JArray(hand.x, hand.z), ["value"] = h.value,
                ["choice"] = Set(choice), ["used"] = JObject.FromObject(plan.used), ["swapped"] = plan.swapped == null ? null : new JArray(plan.swapped), ["values"] = Calm.Copy(), ["mouse"] = m_Mouse, ["asked"] = m_Asked, ["drawn"] = m_Drawn, ["land"] = m_Land
            };
        }

        /// <summary>
        /// Any other change: a slider, a check box, a square, the turning of the whole, a level arrow or the kind of a ramp. The waits there were the longest ones, and only pulls could be repeated.
        /// name: as the panel calls it. choice: how everything was set right before. arrow: the one that was clicked. ramp: whose kind changes.
        /// </summary>
        public Reel(double now, Aim aim, Choice choice, Drawn plan, string name, Drawn.Arrow? arrow, string ramp)
        {
            m_From = now; m_At = aim.at; m_Gone = new HashSet<Id>(plan.remove); m_Set = Set(choice); m_Steps = new JArray(); m_All = new JObject
            {
                ["reel"] = 1, ["change"] = name, ["type"] = plan.type, ["free"] = aim.Free, ["at"] = new JArray(aim.at.x, aim.at.z), ["ramp"] = arrow?.ramp ?? ramp, ["choice"] = m_Set, ["used"] = JObject.FromObject(plan.used), ["swapped"] = plan.swapped == null ? null : new JArray(plan.swapped),
                ["values"] = Calm.Copy(), ["steps"] = m_Steps, ["asked"] = m_Asked, ["drawn"] = m_Drawn, ["land"] = m_Land
            };
            if (arrow != null) { m_All["first"] = arrow.Value.first; m_All["up"] = arrow.Value.up; }
        }

        /// <summary>A slider goes through many values. Of each step only what is set otherwise than in the one before is kept. Nothing for a pull.</summary>
        public void Step(double now, Choice choice)
        {
            if (m_Steps == null) return; var set = Set(choice); var other = new JObject(); foreach (var x in set) if (!JToken.DeepEquals(x.Value, m_Set[x.Key])) other[x.Key] = x.Value.DeepClone();
            if (other.Count == 0) return; m_Set = set; m_Steps.Add(new JArray(Since(now), other));
        }

        /// <summary>
        /// A shape that the game refused, whatever was changed before (owner, 27 December 2026: "im getting a lot of failure for solutions i feel should work"): the last question, the roads as they were laid, and what the game marked.
        /// marks: the kind of each error and where it is. wrong: each road or thing that the game holds for wrong, whether it is of the plan or of the city, and where.
        /// </summary>
        public Reel(double now, Aim aim, Choice choice, Drawn plan, JObject question, IEnumerable<KeyValuePair<string, P>> marks, IEnumerable<KeyValuePair<string, P>> wrong)
        {
            Func<IEnumerable<KeyValuePair<string, P>>, JArray> places = all => new JArray(all.Select(x => new JArray(x.Key, Math.Round(x.Value.x, 2), Math.Round(x.Value.y, 2), Math.Round(x.Value.z, 2))));
            m_From = now; m_At = aim.at; m_Gone = new HashSet<Id>(plan.remove); m_All = new JObject
            {
                ["reel"] = 1, ["type"] = plan.type, ["free"] = aim.Free, ["at"] = new JArray(aim.at.x, aim.at.z), ["choice"] = Set(choice), ["used"] = JObject.FromObject(plan.used), ["swapped"] = plan.swapped == null ? null : new JArray(plan.swapped), ["values"] = Calm.Copy(),
                ["marks"] = places(marks), ["wrong"] = places(wrong), ["asked"] = m_Asked, ["land"] = m_Land,
                ["roads"] = new JArray(plan.roads.Select(r => new JObject { ["prefab"] = r.prefab, ["track"] = r.track, ["from"] = r.from, ["to"] = r.to, ["curve"] = new JArray(r.curve.SelectMany(c => new[] { c.x, c.y, c.z }).Select(v => Math.Round(v, 2))) }))
            };
            if (question != null) Asked(now, question);
        }

        public bool Pulls => m_All["knob"] != null;
        private double Since(double now) => Math.Round(now - m_From, 3);
        public void Mouse(double now, V hand) { double x = Math.Round(hand.x, 2), z = Math.Round(hand.z, 2); if (x == m_X && z == m_Z) return; m_X = x; m_Z = z; m_Mouse.Add(new JArray(Since(now), x, z)); }
        public void Asked(double now, JObject question) => m_Asked.Add(new JObject { ["t"] = Since(now), ["q"] = question.DeepClone() });
        public void Drew(double now, Drawn plan) => m_Drawn.Add(new JObject { ["t"] = Since(now), ["used"] = JObject.FromObject(plan.used), ["red"] = plan.Broken });
        public void LetGo(double now) => m_All["let_go"] = Since(now);

        /// <summary>Takes the next rows of the land, a few in each frame. True once it has all.</summary>
        public bool Land(ICity city, int rows)
        {
            int m = kRows / 2; for (; rows > 0 && m_Land.Count < kRows; rows--) { int i = m_Land.Count; m_Land.Add(string.Join(" ", Enumerable.Range(0, kRows).Select(k => { var p = m_At + new V((i - m) * kCell, (k - m) * kCell); return (city.Water(p) is double w ? w + 3 : city.Ground(p)).ToString("0.00", CultureInfo.InvariantCulture); }))); }
            if (m_Land.Count < kRows) return false; if (m_All["around"] == null) m_All["around"] = Around(city); return true;
        }

        /// <summary>The whole of it. line: what the log says about the pull.</summary>
        public JObject Done(string line) { m_All["line"] = line; return m_All; }

        // ---- to pull it again ----

        /// <summary>Roads, railways and power lines nearby, as the solver reads them, but not those that the interchange takes the place of: the curve of each, in the coordinates of the city.</summary>
        private JArray Around(ICity city)
        {
            var r = new V(600, 600); Func<string, Curved, double, JObject> one = (type, c, width) => new JObject { ["type"] = type, ["width"] = Math.Round(width, 1), ["curve"] = new JArray(new[] { c.a, c.b, c.c, c.d }.Select(q => new JArray(Math.Round(q.x, 2), Math.Round(q.y, 2), Math.Round(q.z, 2)))) };
            var all = city.Near(m_At - r, m_At + r).Where(s => !m_Gone.Contains(s.id)).Select(s => one(s.type.name, s.curve, s.width)).ToList(); all.AddRange(city.Wires(m_At - r, m_At + r).Select(c => one("power line", c, 0))); return new JArray(all);
        }

        /// <summary>The heights around the place, between those that were taken. Beyond them it goes on level.</summary>
        public static Func<V, double> Ground(JObject reel)
        {
            var at = new V((double)reel["at"][0], (double)reel["at"][1]); var y = reel["land"].Select(r => ((string)r).Split(' ').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray()).ToArray(); int m = kRows / 2; Func<double, double> held = v => Math.Max(0, Math.Min(2 * m - 1e-6, v));
            return p => { double x = held((p.x - at.x) / kCell + m), z = held((p.z - at.z) / kCell + m); int i = (int)x, k = (int)z; x -= i; z -= k; return (y[i][k] * (1 - x) + y[i + 1][k] * x) * (1 - z) + (y[i][k + 1] * (1 - x) + y[i + 1][k + 1] * x) * z; };
        }

        private static IEnumerable<FieldInfo> Fields => typeof(Choice).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(f => !Choice.Passing(f.Name));
        private static JObject Set(Choice c) { var r = new JObject(); foreach (var f in Fields) { object v = f.GetValue(c); r[f.Name] = v == null ? null : v is Recipe t ? t.name : v is Preset s ? new JObject { ["type"] = s.type, ["name"] = s.name } : JToken.FromObject(v); /* a square holds code */ } return r; }
        /// <summary>Everything that the player had set. A field that this version doesn't have is left out, and one that is new stays as it begins.</summary>
        public static Choice Chosen(JObject reel)
        {
            var c = new Choice(); foreach (var f in Fields) if (reel["choice"][f.Name] is JToken v) f.SetValue(c, v.Type == JTokenType.Null ? null : f.FieldType == typeof(Recipe) ? Solver.Recipes.First(r => r.name == (string)v) : f.FieldType == typeof(Preset) ? Preset.Of((string)v["type"]).FirstOrDefault(s => s.name == (string)v["name"]) : v.ToObject(f.FieldType)); return c;
        }
    }
}
