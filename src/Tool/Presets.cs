using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>
    /// A classic variation of an interchange, as a square in the panel (owner, 27 December 2026: "clear icons that show exactly what you get"). Its icon is drawn from the solver's own
    /// plan by tests/presets, so whoever changes a line here or how a type is shaped draws the icons again. Only shapes that the solver finds on ordinary land with two to four lanes.
    /// </summary>
    internal sealed class Preset
    {
        public string name, type;
        /// <summary>The sizes that make it. Everything else is found as usual.</summary>
        public IReadOnlyDictionary<string, double> sizes;
        /// <summary>General settings that belong to its look. They count while it is the square that was clicked last, and only as long as the player hasn't set them, so another square or a tile gives them back.</summary>
        public IReadOnlyDictionary<string, double> rules = new Dictionary<string, double>();
        /// <summary>Where the solver makes the shape of the icon: by how many degrees the crossing is off a right angle, and the lanes. Null: everywhere. Elsewhere the square is grey, so that no icon promises what doesn't come.</summary>
        public Func<double, int, bool> fits;
        /// <summary>
        /// The highways on which the game refuses to build it, as "1+2" for one road, "5+5 apart" for a road for each direction, and "1+2 there" or "5+5 apart there" only where the highway is there already. Found with the game's own checks for all steps of the slider (1 January 2027). The square is
        /// grey there until the shape itself is repaired.
        /// </summary>
        private string[] refused = new string[0];
        public bool Fits(Choice c, Aim aim) => Square(c, aim) && !Refused(aim);
        /// <summary>Whether the angle and the lanes are those that it needs.</summary>
        public bool Square(Choice c, Aim aim) => fits == null || fits(Aim.Slant(aim, c), c.LanesAt(aim));
        private bool Refused(Aim aim) => refused.Length > 0 && aim?.width != null && refused.Any(x => x == aim.width.Text + (aim.width.one == null ? " apart" : "") || aim.there != null && x == aim.width.Text + (aim.width.one == null ? " apart there" : " there"));
        private Preset Not(params string[] highways) { refused = highways; return this; }
        /// <summary>
        /// The plan on its icon as far as it counts for another place: all sizes, which ramp passes over which, and the right turns. tests/presets writes it together with the icon. Null in that tool before it is there.
        /// </summary>
        public JObject shape => m_Shape ?? (PresetShapes.all.TryGetValue(Icon, out string s) ? m_Shape = JObject.Parse(s) : null);
        private JObject m_Shape;
        /// <summary>What to look for: the question for the square in the open (see Choice.Like), and the shape on its icon.</summary>
        /// <summary>start: the square with which a type begins (see Start). Then something also has to come where nothing like it fits. search: the lanes, the angle or a size are others than on the icon, so a smaller one may fit there.</summary>
        internal sealed class Shape { public string question; public JObject icon; public Preset start; public bool search; }
        /// <summary>Name of its picture in src/UI/icons.</summary>
        public string Icon => Catalog.Of(type).icon + "-" + Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        /// <summary>The picture in the panel, which mirrors all of them after a flip. Seen in a mirror, exits are entries, but these two keep their meaning: so each shows the picture of the other.</summary>
        public string IconIn(bool flip) => !flip ? Icon : Icon.EndsWith(kOneExit, StringComparison.Ordinal) ? Icon.Replace(kOneExit, kOneEntry) : Icon.Replace(kOneEntry, kOneExit);
        private const string kOneExit = "one-exit-two-entries", kOneEntry = "two-exits-one-entry";

        /// <summary>The squares of a type, or none. Two tiles that are one interchange share theirs, and each square knows its own tile.</summary>
        public static IReadOnlyList<Preset> Of(string type) => type != null && s_All.TryGetValue(type, out var l) ? l : s_None;

        /// <summary>
        /// How the icons have to be turned to show what one gets: "x" swaps left and right, "y" top and bottom. They are drawn for traffic on the right and not flipped. Flip swaps top and bottom;
        /// where traffic drives on the left it is left and right, or top and bottom where a highway ends, because that one keeps coming from the same side.
        /// </summary>
        public static string Mirror(string joins, bool left, bool flip) { bool ends = joins == "end"; return (left && !ends ? "x" : "") + (flip != (left && ends) ? "y" : ""); }

        /// <summary>
        /// How each type begins: at the smallest size that real roads have (owner, 29 December 2026: "All intersections start at the smallest realistic size as a default"). It is the square "Usual", so a click on that one gives the same again. A type without
        /// a square of its own has one here that isn't shown. Null without a type.
        /// </summary>
        public static Preset Start(string type)
        {
            if (type == null || Solver.Find(type) == null || Catalog.Of(type) == null) return null; var shown = Of(type).FirstOrDefault(p => p.type == type && p.Starts); if (shown != null) return shown;
            lock (s_Starts) return s_Starts.TryGetValue(type, out var p) ? p : s_Starts[type] = new Preset { name = "Start", type = type, sizes = new Dictionary<string, double>(), hidden = true };
        }
        /// <summary>What to ask for as the size of the whole, so that the smallest comes: less than the slider's own end, which some types go below.</summary>
        public static double Least(Recipe type) => Math.Round(Sheet.Realistic(type) * 0.6);
        /// <summary>
        /// Turns a question into one for the smallest shape of the type. What it is stays as in this one: numbers without steps between, such as the corner of the loop. Only the ramps count as the size, so a Full Y would get shorter ramps for
        /// highways that part 300 m earlier, and three flyovers a loop that sticks out: those stay within these ends.
        /// </summary>
        public void Smallest(JObject question)
        {
            var s = (JObject)question["settings"]; var recipe = Solver.Find(type); s.Remove(Settings.kTight); s[Settings.kSize] = Least(recipe); question["nearest"] = false;
            foreach (var k in recipe.knobs) if (s[k.name] == null) { if ((k.preset || k.whole) && k.name != "road_over") s[k.name] = shape?["settings_used"]?[k.name] ?? k.usual; else if (s_Within.TryGetValue(type + "/" + k.name, out var ends)) s[k.name] = new JArray(ends[0], ends[1]); }
        }
        private static readonly Dictionary<string, double[]> s_Within = new Dictionary<string, double[]> { ["Full Y/spread"] = new double[] { 30, 86 }, ["Three flyovers and a loop/loop_radius"] = new double[] { 50, 56 } };
        /// <summary>It is how its type begins: no size makes it.</summary>
        public bool Starts => sizes.Count == 0 && rules.Count == 0;
        /// <summary>It stands in no panel and has no icon.</summary>
        public bool hidden;
        private static readonly Dictionary<string, Preset> s_Starts = new Dictionary<string, Preset>();

        private static readonly Preset[] s_None = new Preset[0];
        private static readonly Dictionary<string, Preset[]> s_All = new[]
        {
            For("Turbine", null, P("Usual", ""), P("Round", "sweep_roundness=100"), P("Long ovals", "sweep_roundness=0,sweep_size=300"), P("Wide", "sweep_size=400"), P("Separate exits", "shared_exits=0")),
            For("Cloverstack", null, P("Usual", ""), P("Loops inside", "flyover_lead=0").Not("1+2 there"), P("Low ring", "loop_stretch=140"), P("Wide flyovers", "flyover_radius=320"), P("Separate exits", "shared_exits=0,shared_entries=0").Not("2+3 there")),
            For("Stack", null, P("Usual", ""), P("Wide ring", "swing=25"), Middle().Not("1+2"), P("Separate exits", "shared_exits=0,shared_entries=0"), P("Ring, separate exits", "shared_exits=0,shared_entries=0,swing=20"), P("Wide, separate exits", "shared_exits=0,shared_entries=0,flyover_radius=320"), P("One exit, two entries", "shared_entries=0"), P("Two exits, one entry", "shared_exits=0,shared_entries=1").Not("2+2 apart there")),
            For("Three flyovers and a loop", null, P("Usual", ""), P("Loop, corner 1", "corners=0").Not("2+3 there"), P("Loop, corner 2", "corners=1"), P("Loop, corner 3", "corners=2"), P("Large loop", "loop_radius=90"), P("Wide flyovers", "flyover_radius=320").Not("1+2 there"), P("Separate exits", "shared_exits=0,shared_entries=0")),
            For("Pinavia", null, P("Usual", ""), P("Round", "ring_roundness=100"), P("Small", "ring_size=200"), P("Large", "ring_size=420"), P("Large, round", "ring_size=420,ring_roundness=100")),
            For("Roundabout, three levels", null, P("Usual", ""), P("Large ring", "ring_radius=160"), P("Small, long ramps", "ring_radius=70,reach=350")),
            For("Cloverleaf", "Cloverleaf with C-D roads", P("Usual", ""), P("Long loops", "loop_stretch=140"), P("C-D road, highway 1", "cd_roads=1"), P("C-D road, highway 2", "cd_roads=2"), P("C-D roads, both", "", "Cloverleaf with C-D roads"), P("C-D roads, wide gap", "cd_gap=30", "Cloverleaf with C-D roads")),
            For(Crossings.kThree, null, P("Usual", ""), Corner(0), Corner(1), Corner(2), Corner(3), P("C-D road, highway 1", "cd_roads=1"), P("C-D road, highway 2", "cd_roads=2").Not("1+1 there"), P("No C-D roads", "cd_roads=0")),
            For("Trumpet", null, P("Usual", ""), P("Compact", "swing_radius=100,loop_stretch=0"), P("Long loop", "loop_stretch=110"), P("Wide outer ramps", "outer_radius=300"), P("Wide swing", "swing=90")),
            For("Semi-directional T", null, P("Usual", ""), P("Swing out", "swing=40"), P("Wide curves", "outer_radius=300"), P("Wide flyovers", "left_radius=320"), P("Long straight", "lead=200")),
            For("Evenly split Y", null, P("Usual", ""), P("Tight", "left_radius=90"), P("Wide, low", "left_radius=450"), P("Arms at 150°", "arms=150"), P("Arms at 100°", "arms=100")),
            For("Narrow Y", null, P("Usual", ""), P("One ramp inside", "outside=0"), P("Arms at 60°", "arms=60"), P("Arms at 80°", "arms=80"), P("60°, ramp inside", "arms=60,outside=0")),
            For(Ends.kFork, null, P("Usual", ""), P("Arms at 70°", "arms=70").Not("2+2 there", "2+3 there"), P("Arms at 90°", "arms=90").Not("2+2 there", "2+3 there", "5+5 apart there"), P("Arms at 130°", "arms=130").Not("2+2 there", "2+3 there", "5+5 apart there"), P("Wide curves", "left_radius=500,outer_radius=500").Not("5+5 apart there")),
            For("Full Y", null, P("Usual", ""), P("Wide curves", "outer_radius=300"), P("Highways close", "spread=30"), P("Highways apart", "spread=130"), P("Long straight", "lead=160")),
            For("Diamond", null, P("Usual", ""), P("Wide", "road_distance=130"), P("Long, narrow", "road_distance=55,reach=520"), P("Roundabout 1", "roundabouts=1"), P("Roundabout 2", "roundabouts=2")),
            For(Frontage.kName, null, P("Usual", ""), P("Ramps to junctions", "frontage_ramps=2"), P("Hooks, two-way", "frontage_ramps=3"), P("Wide", "road_distance=130"), P("Long ramps", "reach=520")),
            For(Split.kName, null, P("Usual", ""), P("Streets far apart", "street_distance=320"), P("Crossing ramps", "between_streets=2"), P("Crossing ramps, long", "between_streets=2,street_distance=600")),
            For("Single point (SPUI)", null, P("Usual", ""), P("Compact", "reach=160"), P("Road above", "road_over=1"), P("Long ramps", "reach=420")),
            For("Diverging diamond", null, P("Usual", ""), P("Long ramps", "reach=520").Not("5+5 apart"), P("Wide", "road_distance=160,cross_angle=55")),
            For("Double roundabout", "Dogbone", P("Two roundabouts", "").Not("4+4 apart"), P("Wide apart", "ring_radius=50,road_distance=140"), P("Long ramps", "reach=520"), P("Dogbone", "", "Dogbone"), P("Slim dogbone", "ring_radius=24,road_distance=90", "Dogbone"), P("Long dogbone", "road_distance=200", "Dogbone"), P("Long, slim dogbone", "ring_radius=24,road_distance=200", "Dogbone")),
            For("Spiral", null, P("Usual", ""), P("One leg", "spiral_legs=1,leg_phase_1=450"), P("Four legs", "spiral_legs=4"), P("Six legs", "spiral_legs=6"), P("Nanpu Bridge", "climb_height=46,legs_over=1,leg_phase_1=340,leg_phase_2=430,leg_phase_3=463"), P("One more turn", "leg_phase_1=630,leg_phase_2=720,leg_phase_3=810")),
            For("Roundabout, two levels", null, P("Usual", ""), P("Large ring", "ring_radius=160"), P("Small, long ramps", "ring_radius=70,reach=420")),
            For("Partial cloverleaf A", null, P("Usual", ""), P("Small loops", "loop_radius=50,around=120"), P("Roundabout 1", "roundabouts=1"), P("Roundabout 2", "roundabouts=2"), P("Two roundabouts", "roundabouts=3")),
            For("Partial cloverleaf B", null, P("Usual", ""), P("Small loops", "loop_radius=50,around=120"), P("Roundabout 1", "roundabouts=1"), P("Roundabout 2", "roundabouts=2"), P("Two roundabouts", "roundabouts=3")),
            For("Partial cloverleaf A, two ramps a side", null, P("Usual", ""), P("Small loops", "loop_radius=50,around=120"), P("Roundabout 1", "roundabouts=1"), P("Roundabout 2", "roundabouts=2"), P("Two roundabouts", "roundabouts=3")),
            For("Road cloverleaf", null, P("Usual", ""), P("Small loops", "loop_radius=50,around=120"), P("No loop, corner 1", "open_corner=1"), P("No loop, corner 2", "open_corner=2"), P("No loop, corner 3", "open_corner=3"), P("No loop, corner 4", "open_corner=4")),
            For("Folded diamond", null, P("Usual", ""), P("Small loops", "loop_radius=50"), P("Loops inside", "around=120"), P("Roundabout 1", "roundabouts=1"), P("Roundabout 2", "roundabouts=2"), P("Two roundabouts", "roundabouts=3")),
            For("Half diamond", null, P("Usual", ""), P("Wide", "road_distance=130"), P("Long, narrow", "road_distance=55,reach=520")),
        }.SelectMany(x => x).ToDictionary(x => x.Key, x => x.Value);

        private static KeyValuePair<string, Preset[]>[] For(string type, string other, params Preset[] squares)
        {
            foreach (var p in squares) p.type = p.type ?? type; return new[] { type, other }.Where(t => t != null).Select(t => new KeyValuePair<string, Preset[]>(t, squares)).ToArray();
        }

        /// <summary>
        /// The Stack as in the owner's photo: opposite flyovers side by side, all through the middle. Flyovers that don't swing out and have short straights go there, and the solver finds the bend. On a slant or with
        /// four lanes no pillar has room under them, and at 70 or 115 degrees opposite ones cross again.
        /// </summary>
        private static Preset Middle() { var p = P("Through the middle", "swing=0,flyover_lead=30"); p.rules = new Dictionary<string, double> { ["joint_angle"] = 12 }; p.fits = (slant, lanes) => lanes <= 2 ? slant <= 10 : lanes == 3 && slant <= 5; return p; }

        /// <summary>On one road an exit and an entry of the flyover meet the highway 55 m apart, which is too close for the game with four lanes or more. Which corners that hits with 1+3 lanes depends on the wider side, so there all are grey.</summary>
        private static Preset Corner(int i) => P("Flyover, corner " + (i + 1), "corners=" + i).Not("2+2", "1+3", "2+3");

        private static Preset P(string name, string sizes, string type = null) => new Preset
        {
            name = name, type = type, sizes = sizes.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')).ToDictionary(x => x[0], x => double.Parse(x[1], CultureInfo.InvariantCulture))
        };
    }
}
