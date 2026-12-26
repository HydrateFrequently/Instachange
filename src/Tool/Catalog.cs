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

        private static Tile T(string type, string icon, string title, string text) => new Tile { type = type, icon = icon, title = title, text = text };

        /// <summary>The tile behind the interchanges: it cleans up the traffic rules of those that are there.</summary>
        public static readonly Tile Clean = new Tile { name = "Clean up", icon = "clean-up", title = "Clean up traffic rules", text = "Fixes turns and right of way at interchanges you already have. Saves the city first." };

        public static readonly IReadOnlyList<Tile> Tiles = new[]
        {
            T(null, "best-fit", "Best fit", "Picks the best type for the spot. Point at highways, a junction or free land."),
            // Two highways that cross.
            T("Turbine", "turbine", "Turbine", "Left turns curve around the middle. Few levels."),
            T("Cloverstack", "cloverstack", "Cloverstack", "Two loops, two flyovers. No weaving."),
            T("Stack", "stack", "Stack", "Four flyovers. The fastest left turns, tall bridges."),
            T("Three flyovers and a loop", "three-flyovers", "Three flyovers and a loop", "One loop, three flyovers. Needs one free corner."),
            T("Pinavia", "pinavia", "Pinavia", "One wide ring. No lane changes."),
            T("Roundabout, three levels", "roundabout-three", "Three-level roundabout", "Highways run through. Turns use a roundabout between them."),
            T("Cloverleaf", "cloverleaf", "Cloverleaf", "Four loops, one bridge. Cheap, but traffic weaves."),
            T("Cloverleaf with C-D roads", "cloverleaf-cd", "Cloverleaf with C-D roads", "Traffic weaves on its own road, beside the highway."),
            // One highway ends at another.
            T("Trumpet", "trumpet", "Trumpet", "For a highway that ends. One loop, one bridge."),
            T("Semi-directional T", "semi-directional", "Semi-directional T", "For a highway that ends. Two flyovers, no loop."),
            T("Evenly split Y", "even-y", "Evenly split Y", "Three equal highways meet."),
            T("Narrow Y", "narrow-y", "Narrow Y", "A highway splits in two. Every direction is connected."),
            T("Full Y", "full-y", "Full Y", "For a highway that ends. The straightest flyovers."),
            // A road that crosses a highway.
            T("Diamond", "diamond", "Diamond", "Four ramps, two junctions. Small and cheap."),
            T("Single point (SPUI)", "spui", "Single point", "One junction with traffic lights. Compact, for busy roads."),
            T("Diverging diamond", "diverging", "Diverging diamond", "The road swaps sides, so left turns meet no traffic."),
            T("Double roundabout", "double-roundabout", "Double roundabout", "A diamond with two roundabouts."),
            T("Dogbone", "dogbone", "Dogbone", "Two roundabouts joined into one. Gentler bends."),
            T("Roundabout, two levels", "roundabout-two", "Two-level roundabout", "A large roundabout over the highway."),
            T("Partial cloverleaf A", "partial-a", "Partial cloverleaf A", "Loops lead onto the highway."),
            T("Partial cloverleaf B", "partial-b", "Partial cloverleaf B", "Loops lead off the highway."),
            T("Partial cloverleaf A, two ramps a side", "partial-a-two", "Partial cloverleaf, four ramps", "Like type A, with four ramps."),
            T("Road cloverleaf", "road-cloverleaf", "Road cloverleaf", "Loops in four corners, no left turns. Traffic weaves."),
            T("Folded diamond", "folded", "Folded diamond", "All ramps on one side. Flip changes the side."),
            T("Half diamond", "half-diamond", "Half diamond", "Two ramps, for half of the directions."),
        };

        /// <summary>The tile of a type, or null. A mirror image that is a type of its own, for AI agents, has that of the other one: the player flips it.</summary>
        public static Tile Of(string type) => type == null ? null : Tiles.FirstOrDefault(t => t.type == type) ?? Tiles.FirstOrDefault(t => t.type != null && type.StartsWith(t.type + ",", StringComparison.Ordinal));
        /// <summary>What an interchange is called. Loops that lead onto the highway lead off it in the mirror, so a partial cloverleaf A is a B then.</summary>
        public static string Title(string title, bool flipped)
        {
            const string kA = "Partial cloverleaf A", kB = "Partial cloverleaf B"; return !flipped ? title : title == kA ? kB : title == kB ? kA : title;
        }

        /// <summary>The names of a setting and what it does, for the panel.</summary>
        private static readonly string[] s_Settings =
        {
            "ramp_lanes", "Ramp lanes", "2 for heavy traffic. Loops keep one lane.",
            "lane_drop", "Lane ends at exit", "0: none. 1: first highway. 2: second. 3: both. Needs 3 lanes.",
            "lane_back", "Lane comes back", "On: it begins again at the entry. Off: only for new highways.",
            "joint_angle", "Ramp angle", "Smaller looks smoother and needs more length.",
            "joint_length", "Straight at ramp ends", "Straight piece where a ramp leaves or joins.",
            "extra_lane", "Exit lane", "Length of the lane before exits.",
            "entry_lane", "Entry lane", "Length of the lane after entries. Longer gives more room to merge.",
            "leg_length", "Road end length", "How far road ends stand out.",
            "leg_to_ground", "Road ends on ground", "Off: they may end on a bridge, which is shorter.",
            "leg_radius", "Gap change", "How gently the gap between directions changes.",
            "ramp_slope", "Steepest ramp", "Steepest grade for ramps.",
            "highway_slope", "Steepest highway", "Steepest grade for highways.",
            "road_slope", "Steepest road", "Steepest grade for the crossing road.",
            "clearance", "Clearance", "Height from one road to the next.",
            "clearance_existing", "Clearance, existing", "Height over roads and railways already there.",
            "max_height", "Height limit", "No road goes higher above the ground.",
            "max_cutting", "Depth limit", "No road goes deeper below the ground.",
            "ditch_sides", "Land sides", "Beside ditches and raised roads. Gentle: grass, more land. Steep: bare rock.",
            "longest_span", "Longest span", "Between two pillars.",
            "pillar_gap", "Pillar to road", "From a pillar to the road below.",
            "least_loop_radius", "Tightest loop", "Smallest bend for loops.",
            "least_ramp_radius", "Tightest ramp", "Smallest bend for other ramps.",
            "weave_distance", "Entry to exit", "Shortest distance from an entry to the next exit.",
            "outer_radius", "Right turns", "Bend size.",
            "outer_distance", "Right turns", "Distance from the middle.",
            "sweep_size", "Left turns", "Distance from the middle.",
            "flyover_radius", "Flyovers", "Bend size.",
            "left_radius", "Left turns", "Bend size.",
            "loop_radius", "Loops", "Bend size.",
            "loop_stretch", "Loop length", "Straight piece in the loop.",
            "loop_reach", "Loop offset", "Distance from the bridge.",
            "loop_start", "Loop offset", "Distance from the crossing.",
            "open_middle", "Open middle", "0%: all left turns meet there. Higher: more room.",
            "flyover_gap", "Flyover gap", "Between opposite flyovers in the middle.",
            "flyover_lead", "Flyover straights", "Straight piece before and after the bend.",
            "sweep_roundness", "Loop shape", "0%: long ovals. 100%: nearly one circle.",
            "split", "Exit to split", "Distance until the ramp splits.",
            "shared_exits", "Shared exits", "One exit for left and right turns.",
            "corners", "Loop corners", "Which corners have loops.",
            "open_corner", "Corner without loop", "0: none. 1 to 4: this corner has no loop.",
            "arms", "Angle of the Y", "180° is a T, 120° an even split.",
            "around_radius", "Way around", "Bend of the outside ramps.",
            "outside", "Both ways outside", "Off: one ramp turns between the arms. Uses less land.",
            "swing", "Swing out", "How far flyovers first turn away.",
            "sweep_swing", "Left turn swing", "How far left turns first turn away.",
            "swing_radius", "Swing bend", "Size of that first bend.",
            "lead", "Bend straights", "Straight piece before and after bends.",
            "spread", "Spread", "Space between the highway's directions.",
            "reach", "Ramp length", "From the crossing to the ramp ends.",
            "road_distance", "Junction distance", "From the crossing to the junctions.",
            "cross_angle", "Crossover angle", "Where the two directions swap sides.",
            "around", "Ramp to loop", "Distance between loops and outer ramps.",
            "cd_roads", "C-D roads", "0: none. 1: first highway. 2: second. 3: both.",
            "roundabouts", "Roundabouts", "0: none. 1: one side. 2: other side. 3: both.",
            "cd_lanes", "C-D road lanes", "Lanes on the roads beside the highways.",
            "cd_gap", "C-D road gap", "Space between the highway and the road beside it.",
            "cd_lead", "Exit to first ramp", "From the highway exit to the first ramp.",
            "ring_radius", "Ring", "Bend of the roundabouts.",
            "dogbone", "Dogbone", "0%: two roundabouts. 100%: gentlest bends.",
            "neck_width", "Neck width", "Space between directions at the highway.",
            "ring_roundness", "Ring shape", "0%: square. 100%: circle.",
            "ring_size", "Ring size", "From the middle to the sides.",
            "entry_radius", "Ring entries", "Bend of roads in and out of the ring.",
            "turn_radius", "Left turns", "Bend size.",
            "slip_radius", "Right turns", "Bend size.",
            "road_over", "Road on top", "Off: the road runs under the highway.",
        };

        private static readonly string[] s_Texts =
        {
            "VARIANT", "Other solutions", "VARIANT_HINT", "Other types that fit here", "PREVIOUS", "Previous", "NEXT", "Next",
            "ROTATION", "Rotation", "ROTATION_HINT", "Right click: 45°. Hold and move: turn freely.", "FLIP", "Flip", "FLIP_HINT", "Mirror image: loops, ramps and levels change sides", "SIDE", "Side", "SIDE_HINT", "Switch to the other side of the highway",
            "PREFER", "Prefer", "compact", "Little land", "flow", "Gentle bends", "low", "Low bridges",
            "SNAP", "Snapping", "SNAP_ROADS", "Snap to highways", "SNAP_ENDS", "Snap to road ends",
            "TRAFFIC", "Traffic rules", "TIDY", "Only intended turns", "TIDY_HINT", "No U-turns or wrong turns at the ramps.",
            "REALISTIC", "Right of way", "REALISTIC_HINT", "Ramps give way, roundabouts go first. Full effect with the Traffic mod.",
            "THROUGH", "Through road", "THROUGH_HIGHWAY", "Highway", "THROUGH_SINGLE", "Two-way highway", "THROUGH_AVENUE", "Avenue", "AVENUE_LANES", "Avenue lanes",
            "LANES", "Lanes", "LANES_HINT", "In each direction", "HIGHWAY_LANES", "Highway lanes", "ROAD_LANES", "Road lanes", "ROAD_LANES_HINT", "In each direction", "SPOKES", "Spokes", "SPOKES_HINT", "How many roads meet", "ANGLE", "Crossing angle", "ANGLE_HINT", "Between the two roads", "GAP", "Middle gap", "GAP_HINT", "Between the highway's directions",
            "BEND_FIRST", "Bend of highway 1", "BEND_SECOND", "Bend of highway 2", "BEND_THROUGH", "Main highway bend", "BEND_ENDING", "Ending highway bend", "BEND_HIGHWAY", "Highway bend", "BEND_ROAD", "Road bend",
            "BEND_HINT", "Middle: straight. Left or right: curved.", "STRAIGHT", "Straight",
            "PLACE", "Place", "shape", "Shape", "joints", "Ramp ends", "legs", "Road ends", "slopes", "Slopes and heights", "limits", "Limits",
            "FIXED", "Locked. Click to unlock.", "FREE", "Automatic. Click to lock.", "HELD", "Click to lock for the next interchange too.",
            "SIMPLE", "Simple", "SIMPLE_HINT", "Main settings", "ADVANCED", "Advanced", "ADVANCED_HINT", "All settings",
            "AUTO", "Auto change all", "AUTO_HINT", "Other sizes follow each change",
            "REACH", "Fits from {A} to {B}.", "HOLDS", "Doesn't fit with the other sizes", "OTHERS", "Adjust the others", "RESET", "Reset all", "UNDO", "Undo the last change", "UNDO_BUILT", "Undo the last interchange. The old roads come back.", "UNDO_NONE", "Nothing to undo", "UNDONE", "Undone", "UNDO_LOST", "Buildings that don't come back: {N}", "UNDO_NOT", "Can't undo here, something is in the way", "UNDO_GONE", "Already gone", "BUILD", "Build", "CLOSE", "Close",
            "SIZE", "Size", "SIZE_HINT", "Longest way across the whole interchange", "GRADE", "Grade", "BEND", "Bend", "HEIGHT", "Height", "USUAL_MOST", "{NAME}. Usual: {A}. Maximum: {B}.", "USUAL_LEAST", "{NAME}. Usual: {A}. Minimum: {B}.", "too_tight", "Bend too tight", "FREEZE", "Freeze", "FREEZE_HINT", "Keep it here and shape it", "UNFREEZE", "Unfreeze", "UNFREEZE_HINT", "Let it follow the pointer again", "KEY", "Key: {A}",
            "SEARCHING", "Searching", "BETTER", "Improving", "READY", "Ready to build", "POINT", "Point at a highway or free land", "PIN", "Click to freeze it here", "BUILT", "Built",
            "WEAVES", "Caution, traffic weaves", "POSSIBLE", "Possible", "DEEP", "Caution, deep roads", "SPAN", "Caution, long spans", "SHORT", "Caution, short ramps", "SHARP", "Caution, sharp angle", "NARROW", "Caution, little room", "OVER", "Over your limit: {A}", "DO_OVER", "Change or unlock it.", "MIXED", "Custom ramps", "ZONED", "Buildings removed: {N}",
            "SIZED", "{NAME}: {N}", "SIZED_ONE", "{NAME}, this ramp: {N}", "DRAG_ALL", "Drag: all of this kind. Shift: only this one. Ctrl: fine steps.", "DRAG_ONE", "Drag: only this ramp",
            "KIND_LOOP", "Ctrl + click: loop", "KIND_FLYOVER", "Ctrl + click: flyover", "KIND_SWEEP", "Ctrl + click: wide left turn", "KIND_RAMP", "Ctrl + click: plain ramp",
            "KIND_ONLY", "No other type for this ramp", "KIND_NONE", "No other type fits here",
            "SIZED_STUB", "{NAME}, this end: {N}", "DRAG_STUBS", "Drag: length of all road ends. Shift: only this one.", "DRAG_STUB", "Drag: only this road end",
            "SNAPPED", "Connected", "SNAP_HOLD", "Connected. Pull away to let go.", "SNAP_KIND", "Other kind of road", "SNAP_ONE_WAY", "Only one direction ends here", "SNAP_SHARP", "Too sharp to connect", "SNAP_ROOM", "No room to connect",
            "DRAG_BEND", "Pull sideways: bend", "SHORTEST", "As short as it gets", "LONGEST", "As long as it gets", "DRAG_RAMP", "Drag: bends this ramp. Shift: moves all of it. Ctrl: fine steps.", "PULLED", "Tightest bend: {N} m", "SWUNG", "Angle: {N}°", "DRAG_CURVE", "Drag: bends this side", "DRAG_THIS", "Drag: {NAME}. Ctrl: fine steps.",  "DRAG_SPOKE", "Pull sideways: turn", "BEND_SIDE", "Bend: {N} m", "BEND_NONE", "Straight", "BEND_SPLIT", "Two bends", "MISSING", "{N} m too short", "question", "Settings don't match", "place", "Wrong spot for this type", "locked", "Unlock highways first", "no_city", "No city loaded", "too_short", "Not enough length", "too_steep", "Too steep",
            "outside", "Too close to the map edge", "in_the_way", "Something in the way", "no_fit", "Doesn't fit here", "too_high", "Too high", "fault", "Something went wrong. See the log.",
            "TO_BRIDGE", "Bridge", "TO_TUNNEL", "Tunnel", "TO_DITCH", "Ditch", "TO_RAISED", "Raised land", "TO_GROUND_RAISED", "Ground, other road on raised land", "TO_GROUND_DITCH", "Ground, other road in a ditch", "TO_GROUND_UNDER", "Ground, other road on a bridge", "TO_GROUND_OVER", "Ground, other road in a tunnel",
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
            "NEAR", "Red parts don't fit. Drag the points.", "NEAR_READY", "Clearance OK",
            "DO_HIGH", "Needs {A} m of height. Raise “Height limit”.",
            "DO_TIGHT", "Raise “{A}” or lower “{B}”.",
            "DO_BEND", "Only room for a {A} m bend. Lower “Tightest ramp” or “Tightest loop”.",
            "DO_PILLAR", "No room for a pillar over {A} m. Raise “Longest span”.",
            "DO_WEAVE", "Exits too close to entries. Lower “Entry to exit”.",
            "DO_ANGLE", "Try another crossing angle.",
            "DO_STRAIGHT", "Highways must run through almost straight.",
            "DO_SPOKES", "Roads too close together. Turn one, or use a larger ring.",
            "DO_HIGHWAYS", "Highways only. Try a roundabout.",
            "DO_too_steep", "No room to climb. Raise “Steepest ramp”, or try flatter land.",
            "DO_too_short", "Try another spot or a smaller type.",
            "DO_in_the_way", "Try another spot, or turn it.",
            "DO_outside", "Move further in.",
            "DO_no_fit", "Change the sizes, or reset them.",
            "DO_place", "Try another spot or type.",
            "DO_question", "Reset the settings.",
        };

        /// <summary>The switch in the game's options that lets sizes go below those of real roads.</summary>
        public const string kTight = "Allow tight bends", kTightAbout = "Lets you shrink interchanges below realistic sizes.";
        /// <summary>The lines on the mod's page in the game's options.</summary>
        public const string kLines = "Performance rendering", kLinesAbout = "Draws thick lines instead of the full preview while you drag. Faster in large cities.";
        public const string kPaint = "Road paint (experimental)", kPaintAbout = "Lane lines like on real motorways. Not finished yet. Off: the game's own lines.";
        public const string kRegion = "Road paint region", kRegionAbout = "How roads are painted. Saved with the city. In the main menu: for new cities.";

        /// <summary>The key, on the same page.</summary>
        public const string kFreeze = "Freeze or unfreeze", kFreezeAbout = "Keeps the interchange in place, or lets it follow the pointer again.";

        public const string kCategory = "Instachange Interchanges", kText = "Instachange.TEXT", kSetting = "Instachange.SETTING", kAbout = "Instachange.ABOUT";

        /// <summary>Ids that stand there twice: the last one would win.</summary>
        internal static IEnumerable<string> Twice() => s_Texts.Where((x, i) => i % 2 == 0).GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key);

        public static bool HasText(string id) { for (int i = 0; i < s_Texts.Length; i += 2) if (s_Texts[i] == id) return true; return false; }

        /// <summary>All texts by the ids that the game's interface asks for.</summary>
        public static Dictionary<string, string> Texts()
        {
            var r = new Dictionary<string, string> { [$"SubServices.NAME[{kCategory}]"] = "Instachange", [$"Assets.SUB_SERVICE_DESCRIPTION[{kCategory}]"] = "Interchanges made to fit the spot." };
            foreach (var t in Tiles.Append(Clean)) { r[$"Assets.NAME[{t.Prefab}]"] = t.title; r[$"Assets.DESCRIPTION[{t.Prefab}]"] = t.text; }
            for (int i = 0; i < s_Settings.Length; i += 3) { r[$"{kSetting}[{s_Settings[i]}]"] = s_Settings[i + 1]; r[$"{kAbout}[{s_Settings[i]}]"] = s_Settings[i + 2]; }
            for (int i = 0; i < s_Texts.Length; i += 2) r[$"{kText}[{s_Texts[i]}]"] = s_Texts[i + 1];
            return r;
        }
    }
}
