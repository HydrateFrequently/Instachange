using System;
using System.Collections.Generic;
using System.Linq;
using RampSolver;

namespace Instachange
{
    /// <summary>The tiles of the road menu's tab and every text that the player sees. Knows nothing of the game.</summary>
    internal static class Catalog
    {
        public sealed class Tile
        {
            /// <summary>Name of the solver's type, or null for the one that finds the best.</summary>
            public string type;
            public string title, text, icon;
            /// <summary>For a tile that is no interchange.</summary>
            public string name;
            /// <summary>Name of the game's prefab object. It stays the same when titles change.</summary>
            public string Prefab => "Instachange " + (name ?? type ?? "Best fit");
            public Recipe Recipe => type == null ? null : Solver.Recipes.First(r => r.name == type);
        }

        private const string kA = "Partial cloverleaf A4", kB = "Partial cloverleaf B4", kA2 = "Partial cloverleaf A2", kB2 = "Partial cloverleaf B2";

        private static Tile T(string type, string icon, string title, string text) => new Tile { type = type, icon = icon, title = title, text = text };

        /// <summary>The tile behind the interchanges: it cleans up the traffic rules of those that are there.</summary>
        public static readonly Tile Clean = new Tile { name = "Clean up", icon = "clean-up", title = "Clean up traffic rules", text = "Fixes turns and right of way at interchanges you already have. Saves the city first." };

        public static readonly IReadOnlyList<Tile> Tiles = new[]
        {
            T(null, "best-fit", "Best fit", "Picks the best type for the spot. Point at highways, a junction or free land."),
            // Two highways that cross.
            T("Turbine", "turbine", "Turbine", "Four flyovers that curve around the middle. Few levels."),
            T("Cloverstack", "cloverstack", "Cloverstack", "Two loops, two flyovers. No weaving."),
            T("Stack", "stack", "Stack", "Four flyovers through the middle. The fastest turns, tall bridges."),
            T("Three flyovers and a loop", "three-flyovers", "Three flyovers and a loop", "One loop, three flyovers. Needs one free corner."),
            T("Pinavia", "pinavia", "Pinavia", "One wide ring. No weaving."),
            T("Roundabout, three levels", "roundabout-three", "Three-level roundabout", "Highways run through. Turns use a roundabout between them."),
            T("Cloverleaf", "cloverleaf", "Cloverleaf", "Four loops, one bridge. Cheap, but traffic weaves."),
            T("Cloverleaf with C-D roads", "cloverleaf-cd", "Cloverleaf with C-D roads", "Traffic weaves on its own road, beside the highway."),
            // One highway ends at another.
            T("Trumpet", "trumpet", "Trumpet", "For a highway that ends. One loop, one bridge."),
            T("Semi-directional T", "semi-directional", "Semi-directional T", "For a highway that ends. Two flyovers, no loop."),
            T("Evenly split Y", "even-y", "Evenly split Y", "Three equal highways meet."),
            T("Narrow Y", "narrow-y", "Narrow Y", "A highway splits in two. Every direction is connected."),
            T("Full Y", "full-y", "Full Y", "For a highway that ends. The straightest flyovers."),
            // A high bridge that comes down.
            T("Spiral", "spiral", "Spiral", "Winds down from a high bridge. Pull its legs around the circle, more than once if you like."),
            // A road that crosses a highway.
            T("Diamond", "diamond", "Diamond", "Four ramps, two junctions. Small and cheap."),
            T("Single point (SPUI)", "spui", "Single point", "One junction with traffic lights. Compact, for busy roads."),
            T("Diverging diamond", "diverging", "Diverging diamond", "The road swaps sides, so ramps cross no oncoming traffic."),
            T("Double roundabout", "double-roundabout", "Double roundabout", "A diamond with two roundabouts."),
            T("Dogbone", "dogbone", "Dogbone", "Two roundabouts joined into one. Gentler curves."),
            T("Roundabout, two levels", "roundabout-two", "Two-level roundabout", "A large roundabout over the highway."),
            T("Partial cloverleaf A", "partial-a", kA, "Loops lead onto the highway. Ramps in all four corners."),
            T("Partial cloverleaf B", "partial-b", kB, "Loops lead off the highway. Ramps in all four corners."),
            T("Partial cloverleaf A, two ramps a side", "partial-a-two", kA2, "Loops lead onto the highway. Ramps in two corners."),
            T("Road cloverleaf", "road-cloverleaf", "Road cloverleaf", "For a road. Loops in all four corners. Traffic weaves."),
            T("Folded diamond", "folded", "Folded diamond", "All ramps on one side. Flip changes the side."),
            T("Half diamond", "half-diamond", "Half diamond", "Two ramps, for half of the directions."),
        };

        /// <summary>The tile of a type, or null. A mirror image that is a type of its own, for AI agents, has that of the other one: the player flips it.</summary>
        public static Tile Of(string type) => type == null ? null : Tiles.FirstOrDefault(t => t.type == type) ?? Tiles.FirstOrDefault(t => t.type != null && type.StartsWith(t.type + ",", StringComparison.Ordinal));
        /// <summary>What an interchange is called. Loops that lead onto the highway lead off it in the mirror, so a partial cloverleaf A is a B then. The number says in how many corners there are ramps.</summary>
        public static string Title(string title, bool flipped)
        {
            return !flipped ? title : title == kA ? kB : title == kB ? kA : title == kA2 ? kB2 : title;
        }

        /// <summary>The names of a setting and what it does, for the panel. One word for one thing, see docs/words.md. No "left" or "right" turns: they swap where traffic drives on the left.</summary>
        private static readonly string[] s_Settings =
        {
            "ramp_lanes", "Ramp lanes", "2 for heavy traffic. Loops keep one lane.",
            "lane_drop", "Lane ends at exit", "The highway's right lane becomes the exit. Needs 3 lanes.",
            "lane_back", "Lane back at entry", "On: it begins again at the entry. Off: only for new highways.",
            "joint_angle", "Ramp angle", "Smaller looks smoother and needs more length.",
            "joint_length", "Ramp end straight", "Straight piece where a ramp leaves or joins.",
            "extra_lane", "Exit lane", "Length of the lane for slowing down before exits.",
            "entry_lane", "Entry lane", "Length of the lane for speeding up after entries.",
            "leg_length", "Road end length", "How far road ends stand out.",
            "leg_to_ground", "Road ends on ground", "Off: they may end on a bridge, which is shorter. Elevation comes on top.",
            "leg_radius", "Middle gap change", "How gently the gap between directions changes.",
            "ramp_slope", "Steepest ramp", "Steepest grade for ramps.",
            "highway_slope", "Steepest highway", "Steepest grade for highways.",
            "road_slope", "Steepest road", "Steepest grade for the crossing road.",
            "clearance", "Clearance", "Height from one road to the next.",
            "clearance_existing", "Clearance, existing", "Height over roads and railways already there.",
            "max_height", "Height limit", "No road goes higher above the ground. Elevation comes on top.",
            "max_cutting", "Depth limit", "No road goes deeper below the ground. Elevation comes on top.",
            "ditch_sides", "Land sides", "Beside ditches and raised roads. Gentle: grass, more land. Steep: bare rock.",
            "longest_span", "Longest span", "Between two pillars.",
            "pillar_gap", "Pillar to road", "From a pillar to the road below.",
            "least_loop_radius", "Tightest loop", "Smallest curve for loops.",
            "least_ramp_radius", "Tightest ramp", "Smallest curve for other ramps.",
            "weave_distance", "Entry to exit", "Shortest distance from an entry to the next exit.",
            "outer_radius", "Outer ramp curve", "Radius of the ramps around the outside.",
            "outer_distance", "Outer ramp distance", "From the crossing to the outer ramps.",
            "sweep_size", "Flyover distance", "From the middle to the flyovers that curve around it.",
            "flyover_radius", "Flyover curve", "Radius of the flyovers.",
            "left_radius", "Flyover curve", "Radius of the flyovers.",
            "loop_radius", "Loop curve", "Radius of the loops.",
            "loop_stretch", "Loop straight", "Straight piece in the loop.",
            "loop_reach", "Loop distance", "From the bridge to the loop.",
            "loop_start", "Loop distance", "From the crossing to the loops.",
            "flyover_lead", "Flyover straight", "Straight piece before and after the curve.",
            "sweep_roundness", "Flyover shape", "0%: long ovals. 100%: nearly one circle.",
            "split", "Exit to split", "Distance until the ramp splits.",
            "shared_exits", "Shared exits", "One exit for flyovers and outer ramps.",
            "corners", "Loop corners", "Which corners have loops.",
            "open_corner", "Corner without loop", "0: none. 1 to 4: this corner has no loop.",
            "arms", "Angle of the Y", "180° is a T, 120° an even split.",
            "around_radius", "Arm to arm curve", "Radius of the ramps between the two arms.",
            "outside", "Arm ramps outside", "Off: one of them turns inside the Y. Uses less land.",
            "swing", "Swing out", "How far the ramp first turns away from the highway.",
            "sweep_swing", "Wide flyover swing", "How far wide flyovers first turn away from the highway.",
            "swing_radius", "Swing curve", "Radius of that first curve.",
            "lead", "Ramp straight", "Straight piece before and after curves.",
            "spread", "Gap for flyovers", "Middle gap of the highway where the flyovers run.",
            "reach", "Ramp length", "From the crossing to the ramp ends.",
            "road_distance", "Junction distance", "From the crossing to the junctions.",
            "cross_angle", "Crossover angle", "Where the two directions swap sides.",
            "around", "Ramp to loop", "Space between a loop and the ramp beside it.",
            "cd_roads", "C-D roads", "0: none. 1: highway 1. 2: highway 2. 3: both.",
            "roundabouts", "Roundabouts", "0: none. 1: one side. 2: other side. 3: both.",
            "cd_lanes", "C-D road lanes", "Lanes on the roads beside the highways.",
            "cd_gap", "C-D road gap", "Space between the highway and the road beside it.",
            "cd_lead", "Exit to first ramp", "From the highway exit to the first ramp.",
            "ring_radius", "Roundabout curve", "Radius of the roundabouts.",
            "dogbone", "Dogbone shape", "0%: two roundabouts. 100%: gentlest curves.",
            "neck_width", "Dogbone neck", "Space between its two directions at the highway.",
            "ring_roundness", "Ring shape", "0%: square. 100%: circle.",
            "ring_size", "Ring size", "From the middle to the sides.",
            "entry_radius", "Ring entry curve", "Radius of the ramps in and out of the ring.",
            "turn_radius", "Inner ramp curve", "Radius of the ramps to the junction in the middle.",
            "slip_radius", "Outer ramp curve", "Radius of the ramps around the outside.",
            "climb_height", "Bridge height", "How far the spiral comes down.",
            "spiral_radius", "Circle curve", "Radius of the lowest circle.",
            "spiral_legs", "Legs", "Roads that leave the circles.",
            "start_phase", "Bridge position", "Where on the circle the bridge comes in.",
            "leg_phase_1", "Leg 1 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_2", "Leg 2 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_3", "Leg 3 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_4", "Leg 4 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_5", "Leg 5 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_6", "Leg 6 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_7", "Leg 7 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_8", "Leg 8 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_9", "Leg 9 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_10", "Leg 10 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_11", "Leg 11 position", "Where it leaves the circle. 360° more is one turn lower.",
            "leg_phase_12", "Leg 12 position", "Where it leaves the circle. 360° more is one turn lower.",
            "road_over", "Road on top", "Off: the road runs under the highway.",
        };

        private static readonly string[] s_Texts =
        {
            "VARIANT", "Other solutions", "VARIANT_HINT", "Other types that fit here", "PREVIOUS", "Previous", "NEXT", "Next",
            "ROTATION", "Rotation", "ROTATION_HINT", "Right click: 45°. Hold and move: turn freely.", "FLIP", "Flip", "FLIP_HINT", "Mirror image: loops, ramps and levels change sides", "SIDE", "Side", "SIDE_HINT", "Switch to the other side of the highway",
            "ELEVATION", "Elevation", "RAISE", "Raise the whole interchange", "LOWER", "Lower the whole interchange", "ELEVATION_HINT", "How far the whole interchange is raised or lowered", "STEP", "Elevation step",
            "PREFER", "Prefer", "compact", "Little land", "flow", "Gentle curves", "low", "Low bridges",
            "LEGS", "Road ends", "LEGS_STRAIGHT", "Straight: pull a road end to change its length", "LEGS_CURVE", "Curve: pull a road end and the ramps follow", "BEND_TIGHT", "Ramp too tight", "BEND_ROOM", "No room to curve further",
            "SNAP", "Snapping", "SNAP_ROADS", "Snap to highways", "SNAP_ENDS", "Connect to close road ends when placed",
            "TRAFFIC", "Traffic rules", "TIDY", "Only intended turns", "TIDY_HINT", "No U-turns or wrong turns at the ramps.",
            "REALISTIC", "Right of way", "REALISTIC_HINT", "Ramps give way, roundabouts go first. Full effect with the Traffic mod.",
            "THROUGH", "Through road", "THROUGH_HIGHWAY", "Highway", "THROUGH_SINGLE", "Two-way highway", "THROUGH_AVENUE", "Avenue", "AVENUE_LANES", "Avenue lanes",
            "LANES", "Lanes", "LANES_HINT", "In each direction", "HIGHWAY_LANES", "Highway lanes", "ROAD_LANES", "Road lanes", "ROAD_LANES_HINT", "In each direction", "SPOKES", "Number of roads", "SPOKES_HINT", "How many roads meet", "ANGLE", "Crossing angle", "ANGLE_HINT", "Between the two roads", "GAP", "Middle gap", "GAP_HINT", "Between the highway's directions",
            "BEND_FIRST", "Highway 1 curve", "BEND_SECOND", "Highway 2 curve", "BEND_THROUGH", "Main highway curve", "BEND_ENDING", "Ending highway curve", "BEND_HIGHWAY", "Highway curve", "BEND_ROAD", "Road curve",
            "BEND_HINT", "Middle: straight. Left or right: curved.", "STRAIGHT", "Straight",
            "shape", "Shape", "joints", "Ramp ends", "legs", "Road ends", "slopes", "Grades and heights", "limits", "Limits", "presets", "Presets",
            "NEARLY_SQUARE", "Needs 2 or 3 lanes and a crossing near 90°.", "PRESET_OFF", "Has no room. Try another middle gap, crossing angle or fewer lanes.",
            "FIXED", "Locked. Click to unlock.", "FREE", "Automatic. Click to lock.", "HELD", "Click to lock for the next interchange too.",
            "SIMPLE", "Simple", "SIMPLE_HINT", "Main settings", "ADVANCED", "Advanced", "ADVANCED_HINT", "All settings",
            "AUTO", "Auto change all", "AUTO_HINT", "Other sizes follow each change",
            "REACH", "Fits from {A} to {B}.", "HOLDS", "Doesn't fit with the other sizes", "SIZE_HOLDS", "Doesn't fit, size is locked", "OTHERS", "Adjust the others", "RESET", "Reset all", "UNDO", "Undo the last change", "UNDO_BUILT", "Undo the last interchange. The old roads come back.", "UNDO_NONE", "Nothing to undo", "UNDONE", "Undone", "UNDO_LOST", "Buildings that don't come back: {N}", "UNDO_NOT", "Can't undo here, something is in the way", "UNDO_GONE", "Already gone", "BUILD", "Build", "CLOSE", "Close",
            "SIZE", "Size", "SIZE_HINT", "Longest way across the whole interchange", "GRADE", "Grade", "BEND", "Curve", "HEIGHT", "Height", "USUAL_MOST", "{NAME}. Usual: {A}. Maximum: {B}.", "USUAL_LEAST", "{NAME}. Usual: {A}. Minimum: {B}.", "too_tight", "Curve too tight", "FREEZE", "Freeze", "FREEZE_HINT", "Keep it here and shape it", "UNFREEZE", "Unfreeze", "UNFREEZE_HINT", "Let it follow the pointer again", "KEY", "Key: {A}",
            "SEARCHING", "Searching", "BETTER", "Improving", "READY", "Ready to build", "NO_SIZE", "No room for {A} m", "POINT", "Point at a highway or free land", "PIN", "Click to freeze it here", "BUILT", "Built",
            "WEAVES", "Caution, traffic weaves", "POSSIBLE", "Possible", "DEEP", "Caution, deep roads", "SPAN", "Caution, long spans", "SHORT", "Caution, short ramps", "SHARP", "Caution, sharp angle", "NARROW", "Caution, little room", "DROP_0", "None", "DROP_1", "First", "DROP_2", "Second", "DROP_3", "Both", "OVER_highway_slope", "Highway too steep", "OVER_ramp_slope", "Ramp too steep", "OVER_road_slope", "Road too steep", "OVER_least_ramp_radius", "Ramp too tight", "OVER_least_loop_radius", "Loop too tight", "OVER_max_height", "Too high",
            "OVER_longest_span", "Span too long", "OVER_pillar_gap", "Pillar too close to a road", "OVER_weave_distance", "Exit too close to entry", "DO_OVER", "Unlock “{A}”.", "RAMP_LIMIT", "One ramp is at its limit", "END_LIMIT", "One road end is at its limit", "MIXED", "Custom ramps", "ZONED", "Buildings removed: {N}",
            "SIZED", "{NAME}: {N}", "SIZED_ONE", "{NAME}, this ramp: {N}", "DRAG_ALL", "Drag: all ramps of this kind", "DRAG_ALONE", "Shift + drag: only this ramp", "DRAG_FINE", "Ctrl + drag: fine steps",
            "KIND_LOOP", "Ctrl + click: change to a loop", "KIND_FLYOVER", "Ctrl + click: change to a flyover", "KIND_SWEEP", "Ctrl + click: change to a wide flyover", "KIND_RAMP", "Ctrl + click: change to a diamond ramp",
            "KIND_ONLY", "No other type for this ramp", "KIND_NONE", "No other type fits here",
            "SIZED_STUB", "{NAME}, this end: {N}", "DRAG_STUBS", "Drag: length of this road end", "DRAG_STUB_ALONE", "Shift + drag: curve only this road end", "DRAG_STUB_S", "Shift + drag: S-curve", "DRAG_SIDE", "Drag sideways: curve this side", "LED", "Only this road end moves",
            "SNAPPED", "Connected", "SNAP_HOLD", "Connected. Pull away to let go.", "SNAP_KIND", "Other kind of road", "SNAP_ONE_WAY", "Only one direction ends here", "SNAP_SHARP", "Too sharp to connect", "SNAP_LINE", "Not in line, use a curve", "SNAP_ROOM", "No room to connect", "SNAP_HIGH", "Too high to connect here", "SNAP_LOW", "Too low to connect here",
            "DRAG_BEND", "Pull sideways: curve it", "NO_ROOM", "No more room for this ramp", "SHORTEST", "As short as it gets", "LONGEST", "As long as it gets", "DRAG_ALL_RAMPS", "Drag: curve all ramps of this kind", "DRAG_RAMP", "Shift + drag: curve only this ramp", "PULLED", "Tightest curve: {N} m", "SWUNG", "Angle: {N}°", "DRAG_CURVE", "Drag: curve this side", "DRAG_THIS", "Drag: {NAME}",  "DRAG_SPOKE", "Drag sideways: turn", "BEND_SIDE", "Curve: {N} m", "BEND_NONE", "Straight", "BEND_SPLIT", "Two curves", "MISSING", "{N} m too short", "question", "Settings don't match", "place", "Wrong spot for this type", "locked", "Unlock highways first", "no_city", "No city loaded", "too_short", "Not enough length", "too_steep", "Too steep",
            "outside", "Too close to the map edge", "in_the_way", "Something in the way", "no_fit", "Doesn't fit here", "too_high", "Too high", "fault", "Something went wrong. See the log.",
            "TO_BRIDGE", "Bridge", "TO_TUNNEL", "Tunnel", "TO_DITCH", "Ditch", "TO_RAISED", "Raised land", "TO_GROUND_RAISED", "Ground, other road on raised land", "TO_GROUND_DITCH", "Ground, other road in a ditch", "TO_GROUND_UNDER", "Ground, other road on a bridge", "TO_GROUND_OVER", "Ground, other road in a tunnel",
            "END_BRIDGE", "Bridge, {N} m high", "END_GROUND", "Ground", "END_DITCH", "Ditch, {N} m deep", "END_TUNNEL", "Tunnel, {N} m deep", "END_STEEP", "Too steep. Pull it out {N} m more.", "END_FULL", "Too steep, even at full length", "END_ROAD", "Another road is in the way",
            "TO_RAMP_OVER", "Ramp up one level", "TO_RAMP_UNDER", "Ramp down one level", "TO_RAMP_DOWN", "Ramp under all roads",
            "level", "No room on this level", "DO_level", "Try another arrow or a steeper ramp.",
            "order", "No room for this order", "DO_order", "Try another arrow or a steeper ramp.",
            "CLEAN", "Clean up traffic rules", "CLEAN_YES", "Save and clean up", "CANCEL", "Cancel",
            "CLEAN_WARN", "Changes traffic rules at {N} junctions. Your own rules stay.\n\nThe city is saved first. Load that save to undo.",
            "CLEAN_WARN_CITY", "Changes traffic rules at {N} junctions of {M} interchanges. Your own rules stay.\n\nThe city is saved first. Load that save to undo.",
            "CLEAN_POINT", "Point at a ramp", "CLEAN_READY", "Clean up {N} junctions", "CLEAN_NOTHING", "No ramps here",
            "CLEAN_CITY", "Whole city", "CLEAN_CITY_HINT", "Clean up every interchange. Asks first.",
            "CLEAN_LOOKING", "Searching", "CLEAN_ASKING", "Waiting for your answer", "CLEAN_SAVING", "Saving the city", "CLEAN_WORKING", "Cleaning up",
            "CLEAN_DONE", "{N} junctions cleaned up", "CLEAN_KEPT", "{N} kept your own rules", "CLEAN_MISSED", "{N} skipped, not readable",
            "CLEAN_RIGHT", "Nothing to clean up", "CLEAN_NONE", "No interchange found", "CLEAN_CANCELLED", "Cancelled", "CLEAN_UNSAVED", "Save failed. Nothing changed.", "CLEAN_OFF", "Turn on a traffic rule first",
            "PAST", "Red lines show the last shape.",
            "NEAR", "Drag the points until it fits.", "NEAR_READY", "Clearance OK",
            "DO_HIGH", "Needs {A} m. Raise “Height limit”.",
            "DO_TIGHT", "Raise “{A}” or lower “{B}”.",
            "DO_BEND", "Lower “Tightest ramp” or “Tightest loop”.",
            "DO_PILLAR", "No pillar fits. Turn it, or raise “Longest span”.",
            "DO_WEAVE", "Exits too close. Lower “Entry to exit”.",
            "DO_ANGLE", "Try another crossing angle.",
            "DO_BEND_LESS", "The highways would cross. Try a gentler curve.",
            "DO_STRAIGHT", "Highways must run through almost straight.",
            "DO_SPOKES", "Roads too close. Turn one, or raise “Size”.",
            "DO_HIGHWAYS", "Highways only. Try a roundabout.",
            "DO_too_steep", "Raise “Steepest ramp”, or try flatter land.",
            "DO_too_short", "Try another spot or a smaller type.",
            "DO_in_the_way", "Raise “Elevation”, turn it, or try another spot.",
            "DO_outside", "Move further in.",
            "DO_no_fit", "Change the sizes, or reset them.",
            "DO_place", "Try another spot or type.",
            // What the game itself refuses, see Reason.Game.
            "game_no", "The game can't build this here", "game_shape", "The game can't build this shape", "DO_game_shape", "Change a size a little, or turn it.",
            "no_money", "Not enough money", "DO_no_money", "Try a smaller type.", "not_owned", "Outside your map tiles", "DO_not_owned", "Buy the tile first, or move it.",
            "in_water", "In water", "DO_in_water", "Raise “Elevation”, or try another spot.", "too_close", "Too close to another road", "DO_too_close", "Raise “Clearance, existing”, or turn it.",
            "DO_game_steep", "Lower “Steepest ramp”, or try flatter land.", "DO_game_tight", "Make the curves larger.",
            "not_joined", "A road end doesn't connect", "DO_not_joined", "Pull that road end, or try another spot.",
            // A number that doesn't fit, see Wrong.cs.
            "RANGE", "Goes from {A} to {B}.", "NEAREST", "Nearest that fits: {A}.", "WAY", "Or change “{A}”.", "WAY_ONLY", "Change “{A}”.", "WAYS", "Or change what is yellow.", "WAYS_ONLY", "Change what is yellow.", "LOOKING", "Looking for what fits.", "TYPE", "Click to type a number.",
            "DO_question", "Reset the settings.",
            "HIGHWAYS", "Highways", "HIGHWAYS_HINT", "Lanes, crossing angle, curves and road ends", "RAMPS", "Ramps", "RAMPS_HINT", "Loops, flyovers, outer ramps and ramp ends",
        };

        /// <summary>The switch in the game's options that lets sizes go below those of real roads.</summary>
        public const string kTight = "Allow tight curves", kTightAbout = "Lets you shrink interchanges below realistic sizes.";
        /// <summary>The lines on the mod's page in the game's options.</summary>
        public const string kLines = "Performance rendering", kLinesAbout = "Draws thick lines instead of the full preview while you drag. Faster in large cities.";
        public const string kPaint = "Road paint (experimental)", kPaintAbout = "Lane lines like on real motorways. Not finished yet. Off: the game's own lines.";
        public const string kDeveloper = "Developer tools", kDeveloperAbout = "For trying things out. Adds a window that changes how pulling roads and ramps feels.";
        public const string kTuning = "Tuning window", kTuningAbout = "Shows the window beside the map while you shape an interchange.";
        public const string kRegion = "Road paint region", kRegionAbout = "How roads are painted. Saved with the city. In the main menu: for new cities.";

        /// <summary>The key, on the same page.</summary>
        public const string kFreeze = "Freeze or unfreeze", kFreezeAbout = "Keeps the interchange in place, or lets it follow the pointer again.";

        public const string kCategory = "Instachange Interchanges", kText = "Instachange.TEXT", kSetting = "Instachange.SETTING", kAbout = "Instachange.ABOUT", kPreset = "Instachange.PRESET";

        /// <summary>Ids that stand there twice: the last one would win.</summary>
        internal static IEnumerable<string> Twice() => s_Texts.Where((x, i) => i % 2 == 0).GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key);

        public static bool HasText(string id) { for (int i = 0; i < s_Texts.Length; i += 2) if (s_Texts[i] == id) return true; return false; }

        /// <summary>All texts by the ids that the game's interface asks for.</summary>
        public static Dictionary<string, string> Texts()
        {
            var r = new Dictionary<string, string> { [$"SubServices.NAME[{kCategory}]"] = Name.kShown, [$"Assets.SUB_SERVICE_DESCRIPTION[{kCategory}]"] = "Interchanges made to fit the spot." };
            foreach (var t in Tiles.Append(Clean)) { r[$"Assets.NAME[{t.Prefab}]"] = t.title; r[$"Assets.DESCRIPTION[{t.Prefab}]"] = t.text; }
            for (int i = 0; i < s_Settings.Length; i += 3) { r[$"{kSetting}[{s_Settings[i]}]"] = s_Settings[i + 1]; r[$"{kAbout}[{s_Settings[i]}]"] = s_Settings[i + 2]; }
            foreach (var p in Tiles.SelectMany(t => Preset.Of(t.type))) r[$"{kPreset}[{p.name}]"] = p.name;
            for (int i = 0; i < s_Texts.Length; i += 2) r[$"{kText}[{s_Texts[i]}]"] = s_Texts[i + 1];
            return r;
        }
    }
}
