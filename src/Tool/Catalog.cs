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
            /// <summary>For a tile that is no interchange, or not the first one of its type.</summary>
            public string name;
            /// <summary>It begins on a two-way highway with a lane each way.</summary>
            public bool rural;
            /// <summary>Name of the game's prefab object. It stays the same when titles change.</summary>
            public string Prefab => "Instachange " + (name ?? type ?? "Best fit");
            public Recipe Recipe => type == null ? null : Solver.Recipes.First(r => r.name == type);
        }

        private const string kA = "Partial cloverleaf A4", kB = "Partial cloverleaf B4", kA2 = "Partial cloverleaf A2", kB2 = "Partial cloverleaf B2";

        private static Tile T(string type, string icon, string title, string text) => new Tile { type = type, icon = icon, title = title, text = text };

        /// <summary>The tile behind the interchanges: it cleans up the traffic rules of those that are there.</summary>
        public static readonly Tile Clean = new Tile { name = "Clean up", icon = "clean-up", title = "Clean up traffic rules", text = "Corrects turns and right of way at existing interchanges. Saves the city first." };

        public static readonly IReadOnlyList<Tile> Tiles = new[]
        {
            T(null, "best-fit", "Best fit", "Weighs land use, curves and bridge heights, and selects the best type for the location."),
            // Two highways that cross.
            T("Turbine", "turbine", "Turbine", "Four flyovers that curve around the centre. Few levels."),
            T("Cloverstack", "cloverstack", "Cloverstack", "Two loops and two flyovers. No weaving."),
            T("Stack", "stack", "Stack", "Four flyovers through the centre. The fastest turns, with tall bridges."),
            T("Three flyovers and a loop", "three-flyovers", "Three flyovers and a loop", "Three flyovers and one loop. Requires one vacant corner."),
            T("Pinavia", "pinavia", "Pinavia", "One wide ring. No weaving."),
            T("Roundabout, three levels", "roundabout-three", "Three-level roundabout", "The highways pass straight through. Turning traffic uses a roundabout between them."),
            T("Cloverleaf", "cloverleaf", "Cloverleaf", "Four loops and a single bridge. Inexpensive, but traffic weaves."),
            T("Cloverleaf with C-D roads", "cloverleaf-cd", "Cloverleaf with C-D roads", "Traffic weaves on separate roads beside the highway."),
            T(Crossings.kThree, "three-loops", "Three loops and a flyover", "A cloverleaf with one flyover. Traffic weaves beside the highway."),
            // One highway ends at another.
            T("Trumpet", "trumpet", "Trumpet", "For a highway that ends at another. One loop and one bridge."),
            T("Semi-directional T", "semi-directional", "Semi-directional T", "For a highway that ends at another. Two flyovers and no loop."),
            T("Evenly split Y", "even-y", "Evenly split Y", "For three equal highways that meet."),
            T("Narrow Y", "narrow-y", "Narrow Y", "For a highway that divides in two. Every direction is connected."),
            T(Ends.kFork, "fork", "Fork", "For a highway that divides in two. The two arms are not connected to each other."),
            T("Full Y", "full-y", "Full Y", "For a highway that ends at another. The straightest flyovers."),
            // A high bridge that comes down.
            T("Spiral", "spiral", "Spiral", "For a highway that descends from a high bridge. Legs leave its circles."),
            // A road that crosses a highway.
            T("Diamond", "diamond", "Diamond", "Four ramps and two junctions. Small and inexpensive."),
            T(Frontage.kName, "frontage", "Diamond with frontage roads", "Streets run beside the highway and receive its ramps."),
            T(Split.kName, "split-diamond", "Split diamond", "A single diamond shared by two neighbouring streets."),
            T("Single point (SPUI)", "spui", "Single point", "One junction with traffic lights. Compact, and suited to busy roads."),
            T("Diverging diamond", "diverging", "Diverging diamond", "The road changes sides, so that ramps cross no oncoming traffic."),
            T("Double roundabout", "double-roundabout", "Double roundabout", "A diamond with two roundabouts."),
            T("Dogbone", "dogbone", "Dogbone", "Two roundabouts merged into one. Gentler curves."),
            T("Roundabout, two levels", "roundabout-two", "Two-level roundabout", "A large roundabout above or below the highway."),
            T("Partial cloverleaf A", "partial-a", kA, "Loops lead onto the highway. Ramps in all four corners."),
            T("Partial cloverleaf B", "partial-b", kB, "Loops lead off the highway. Ramps in all four corners."),
            T("Partial cloverleaf A, two ramps a side", "partial-a-two", kA2, "Loops lead onto the highway. Ramps in two corners."),
            T("Road cloverleaf", "road-cloverleaf", "Road cloverleaf", "For a road that crosses a highway. Loops in all four corners. Traffic weaves."),
            T("Folded diamond", "folded", "Folded diamond", "All ramps on one side of the road. Flip selects the other side."),
            T("Half diamond", "half-diamond", "Half diamond", "Two ramps that serve half of the directions."),
        };

        private static Tile R(string type, string icon, string title, string text) => new Tile { type = type, icon = "rural-" + icon, title = title, text = text, rural = true, name = title };
        /// <summary>The same types on the small highway of the countryside, with a lane each way (owner, 29 December 2026). They stand behind those of a street, and the slider can still change the road.</summary>
        public static readonly IReadOnlyList<Tile> Rural = new[]
        {
            R("Diamond", "diamond", "Rural diamond", "A diamond on a highway with one lane in each direction."),
            R("Half diamond", "half-diamond", "Rural half diamond", "Two ramps on a highway with one lane in each direction."),
            R("Folded diamond", "folded", "Rural folded diamond", "All ramps on one side, on a highway with one lane in each direction."),
            R("Double roundabout", "double-roundabout", "Rural roundabouts", "Two roundabouts on a highway with one lane in each direction."),
        };
        /// <summary>All of them in the order of the tab.</summary>
        public static IEnumerable<Tile> All => Tiles.Concat(Rural).Concat(new[] { Clean });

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
            "ramp_lanes", "Ramp lanes", "2 suits heavy traffic. Loops keep one lane.",
            "ramp_end_lanes", "Lanes at the street", "Exit ramps widen before the street, so that more vehicles can wait.",
            "lane_drop", "Lane ends at exit", "The right lane of the highway becomes the exit. Requires 3 lanes.",
            "lane_back", "Lane back at entry", "On: the lane resumes at the entry. Off: only for new highways.",
            "joint_angle", "Ramp angle", "A smaller angle appears smoother and requires more length.",
            "joint_length", "Ramp end straight", "Straight section where a ramp leaves or joins.",
            "extra_lane", "Exit lane", "Length of the deceleration lane before an exit.",
            "entry_lane", "Entry lane", "Length of the acceleration lane after an entry.",
            "leg_length", "Road end length", "How far the road ends extend beyond the last ramp.",
            "lookout", "Survey ellipse", "How far out the mod surveys the land. It does not lengthen any road.",
            "leg_to_ground", "Road ends on ground", "Off: road ends may stop on a bridge, which is shorter. Elevation is added.",
            "leg_radius", "Middle gap change", "How gradually the gap between the directions changes.",
            "ramp_slope", "Steepest ramp", "Maximum grade for ramps.",
            "highway_slope", "Steepest highway", "Maximum grade for highways.",
            "road_slope", "Steepest road", "Maximum grade for the crossing road.",
            "clearance", "Clearance", "Height between a road and the road above it.",
            "clearance_existing", "Clearance, existing", "Height above existing roads and railways.",
            "max_height", "Height limit", "Maximum height of any road above the ground. Elevation is added.",
            "max_cutting", "Depth limit", "Maximum depth of any road below the ground. Elevation is added.",
            "ditch_sides", "Land sides", "Steepness of the land beside roads. It can be dragged on the map.",
            "longest_span", "Longest span", "Maximum length of a bridge between two pillars.",
            "pillar_gap", "Pillar to road", "Minimum space between a pillar and the road below.",
            "least_loop_radius", "Tightest loop", "Minimum radius for loops.",
            "least_ramp_radius", "Tightest ramp", "Minimum radius for all other ramps.",
            "weave_distance", "Entry to exit", "Minimum distance from an entry to the next exit.",
            "outer_radius", "Outer ramp curve", "Radius of the ramps around the outside.",
            "outer_distance", "Outer ramp distance", "From the crossing to the outer ramps.",
            "sweep_size", "Flyover distance", "From the centre to the flyovers that curve around it.",
            "flyover_radius", "Flyover curve", "Radius of the flyovers.",
            "left_radius", "Flyover curve", "Radius of the flyovers.",
            "loop_radius", "Loop curve", "Radius of the loops.",
            "loop_stretch", "Loop straight", "Straight section within the loop.",
            "loop_reach", "Loop distance", "From the bridge to the loop.",
            "loop_start", "Loop distance", "From the crossing to the loops.",
            "flyover_lead", "Flyover straight", "Straight section before and after the curve.",
            "sweep_roundness", "Flyover shape", "0%: long ovals. 100%: a near circle.",
            "split", "Exit to split", "Distance from the exit to the point where the ramp divides.",
            "shared_exits", "Shared exits", "One exit for flyovers and outer ramps.",
            "shared_entries", "Shared entries", "One entry for flyovers and outer ramps.",
            "corners", "Loop corners", "The corners that have loops.",
            "open_corner", "Corner without loop", "0: every corner has a loop. 1 to 4: that corner has none.",
            "arms", "Angle of the Y", "180° is a T. 120° is an even split.",
            "around_radius", "Arm to arm curve", "Radius of the ramps between the two arms.",
            "outside", "Arm ramps outside", "Off: one of them turns inside the Y, which occupies less land.",
            "swing", "Swing out", "How far the ramp first turns away from the highway.",
            "sweep_swing", "Wide flyover swing", "How far wide flyovers first turn away from the highway.",
            "swing_radius", "Swing curve", "Radius of that first curve.",
            "lead", "Ramp straight", "Straight section before and after curves.",
            "spread", "Gap for flyovers", "Middle gap of the highway in which the flyovers run.",
            "reach", "Ramp length", "From the crossing to the ramp ends.",
            "road_distance", "Junction distance", "From the crossing to the junctions.",
            "frontage_ramps", "Frontage road ramps", "1: they join one-way streets. 2: they end at the junctions. 3: hooks with two-way streets.",
            "hook_radius", "Hook curve", "Radius of the hooks before the frontage road.",
            "street_distance", "Street distance", "From the first street to the second.",
            "between_streets", "Between the streets", "1: one-way streets. 2: ramps that cross on bridges.",
            "cross_angle", "Crossover angle", "Angle at which the two directions change sides.",
            "around", "Ramp to loop", "Space between a loop and the ramp beside it.",
            "cd_roads", "C-D roads", "0: none. 1: highway 1. 2: highway 2. 3: both.",
            "roundabouts", "Roundabouts", "0: none. 1: one side. 2: the other side. 3: both.",
            "cd_lanes", "C-D road lanes", "Lanes on the roads beside the highways.",
            "cd_gap", "C-D road gap", "Space between the highway and the road beside it.",
            "cd_lead", "Exit to first ramp", "From the highway exit to the first ramp.",
            "ring_radius", "Roundabout curve", "Radius of the roundabouts.",
            "dogbone", "Dogbone shape", "0%: two roundabouts. 100%: the gentlest curves.",
            "neck_width", "Dogbone neck", "Space between its two directions at the highway.",
            "ring_roundness", "Ring shape", "0%: a square. 100%: a circle.",
            "ring_size", "Ring size", "From the centre to the sides.",
            "entry_radius", "Ring entry curve", "Radius of the ramps into and out of the ring.",
            "turn_radius", "Inner ramp curve", "Radius of the ramps to the central junction.",
            "slip_radius", "Outer ramp curve", "Radius of the ramps around the outside.",
            "climb_height", "Bridge height", "Height from which the spiral descends.",
            "spiral_radius", "Circle curve", "Radius of the lowest circle.",
            "spiral_legs", "Legs", "Number of roads that leave the circles.",
            "legs_over", "Fewer turns", "Legs leave sooner, and some pass over others.",
            "start_phase", "Bridge position", "Where the bridge joins the circle.",
            "leg_phase_1", "Leg 1 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_2", "Leg 2 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_3", "Leg 3 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_4", "Leg 4 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_5", "Leg 5 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_6", "Leg 6 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_7", "Leg 7 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_8", "Leg 8 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_9", "Leg 9 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_10", "Leg 10 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_11", "Leg 11 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "leg_phase_12", "Leg 12 position", "Where the leg leaves the circles. Another 360° is one turn lower.",
            "road_over", "Road on top", "Off: the road passes below the highway.",
        };

        private static readonly string[] s_Texts =
        {
            "VARIANT", "Other solutions", "VARIANT_HINT", "Other types that fit here", "PREVIOUS", "Previous", "NEXT", "Next",
            "ROTATION", "Rotation", "ROTATION_HINT", "Click to enter a number. On the map, right-click: 45°. Hold and move: turn freely.", "FLIP", "Flip", "FLIP_HINT", "Mirror image: loops, ramps and levels change sides", "SIDE", "Side", "SIDE_HINT", "Move to the other side of the highway",
            "ELEVATION", "Elevation", "RAISE", "Raise the entire interchange", "LOWER", "Lower the entire interchange", "ELEVATION_HINT", "Height by which the entire interchange is raised or lowered", "STEP", "Elevation step",
            "PREFER", "Prefer", "compact", "Little land", "flow", "Gentle curves", "low", "Low bridges",
            "LEGS", "Road ends", "LEGS_STRAIGHT", "Straight: dragging a road end changes its length", "LEGS_CURVE", "Curve: dragging a road end curves the road, and its ramps follow", "BEND_TIGHT", "Ramp too tight", "BEND_ROOM", "No room to curve further",
            "SNAP", "Snapping", "SNAP_ROADS", "Snap to highways", "SNAP_ENDS", "Connect to nearby road ends when placed",
            "TRAFFIC", "Traffic rules", "TIDY", "Only intended turns", "TIDY_HINT", "Prevents U-turns and wrong turns at the ramps.",
            "REALISTIC", "Right of way", "REALISTIC_HINT", "Ramps give way, and roundabouts have priority. Takes full effect with the Traffic mod.",
            "THROUGH", "Through road", "THROUGH_HIGHWAY", "Highway", "THROUGH_AVENUE", "Avenue", "AVENUE_LANES", "Avenue lanes",
            "LANES", "Lanes", "LANES_HINT", "In each direction", "HIGHWAY", "Highway", "HIGHWAY_HINT", "From one road for both directions to two wide roads. The numbers are lanes per direction", "HIGHWAY_SWAP", "Assign the additional lanes to the other direction", "ROAD_LANES", "Road lanes", "ROAD_LANES_HINT", "In each direction", "SPOKES", "Number of roads", "SPOKES_HINT", "The number of roads that meet", "ANGLE", "Crossing angle", "ANGLE_HINT", "Between the two roads", "GAP", "Middle gap", "GAP_HINT", "Between the two directions of the highway",
            "BEND_FIRST", "Highway 1 curve", "BEND_SECOND", "Highway 2 curve", "BEND_THROUGH", "Main highway curve", "BEND_ENDING", "Ending highway curve", "BEND_HIGHWAY", "Highway curve", "BEND_ROAD", "Road curve",
            "BEND_HINT", "Centre: straight. Left or right: curved.", "STRAIGHT", "Straight",
            "shape", "Shape", "joints", "Ramp ends", "legs", "Road ends", "slopes", "Grades and heights", "limits", "Limits", "presets", "Presets",
            "NEARLY_SQUARE", "Requires 2 or 3 lanes and a crossing near 90°.", "PRESET_OFF", "Does not fit. Try another middle gap, another crossing angle or fewer lanes.",
            "FIXED", "Locked. Click to unlock.", "FREE", "Automatic. Click to lock.", "HELD", "Click to lock for the next interchange as well.",
            "SIMPLE", "Simple", "SIMPLE_HINT", "Main settings", "ADVANCED", "Advanced", "ADVANCED_HINT", "All settings",
            "AUTO", "Auto change all", "AUTO_HINT", "Other sizes adapt to each change",
            "REACH", "Fits from {A} to {B}.", "HOLDS", "Does not fit the other sizes", "SIZE_HOLDS", "Does not fit, size is locked", "OTHERS", "Adjust the others", "RESET", "Reset all", "UNDO", "Undo the last change", "UNDO_BUILT", "Undo the last interchange and restore the old roads", "UNDO_NONE", "Nothing to undo", "UNDO_BULLDOZER", "Bulldozed objects cannot be restored", "BULLDOZER", "Bulldozer", "BULLDOZER_BACK", "Click the bulldozer again to return.", "UNDONE", "Undone", "UNDO_LOST", "Buildings not restored: {N}", "UNDO_NOT", "Cannot undo, something is in the way", "UNDO_GONE", "Already removed", "BUILD", "Build", "CLOSE", "Close",
            "SIZE", "Size", "SIZE_HINT", "Longest distance across the entire interchange", "GRADE", "Grade", "BEND", "Curve", "HEIGHT", "Height", "USUAL_MOST", "{NAME}. Usual: {A}. Maximum: {B}.", "USUAL_LEAST", "{NAME}. Usual: {A}. Minimum: {B}.", "too_tight", "Curve too tight", "FREEZE", "Freeze", "FREEZE_HINT", "Hold it in position and shape it", "UNFREEZE", "Unfreeze", "UNFREEZE_HINT", "Let it follow the pointer again", "KEY", "Key: {A}",
            "SEARCHING", "Searching", "BETTER", "Refining", "READY", "Ready to build", "NO_SIZE", "No room for {A} m", "POINT", "Point at a highway or vacant land", "PIN", "Click to freeze it in position", "BUILT", "Built",
            "WEAVES", "Caution, traffic weaves", "POSSIBLE", "Possible", "DEEP", "Caution, deep roads", "SPAN", "Caution, long spans", "SHORT", "Caution, short ramps", "SHARP", "Caution, sharp angle", "NARROW", "Caution, little room", "DROP_0", "None", "DROP_1", "First", "DROP_2", "Second", "DROP_3", "Both", "OVER_highway_slope", "Highway too steep", "OVER_ramp_slope", "Ramp too steep", "OVER_road_slope", "Road too steep", "OVER_least_ramp_radius", "Ramp too tight", "OVER_least_loop_radius", "Loop too tight", "OVER_max_height", "Too high",
            "OVER_longest_span", "Span too long", "OVER_pillar_gap", "Pillar too close to a road", "OVER_weave_distance", "Exit too close to the entry", "DO_OVER", "Unlock “{A}”.", "RAMP_LIMIT", "One ramp is at its limit", "END_LIMIT", "One road end is at its limit", "MIXED", "Custom ramps", "ZONED", "Buildings removed: {N}",
            "SLOPE", "Slopes: {N}°", "DRAG_SLOPE", "Drag: make all slopes gentler or steeper",
            "SIZED", "{NAME}: {N}", "SIZED_ONE", "{NAME}, this ramp: {N}", "DRAG_ALL", "Drag: all ramps of this kind", "DRAG_ALONE", "Shift + drag: only this ramp", "DRAG_FINE", "Ctrl + drag: fine steps",
            "KIND_LOOP", "Ctrl + click: change to a loop", "KIND_FLYOVER", "Ctrl + click: change to a flyover", "KIND_SWEEP", "Ctrl + click: change to a wide flyover", "KIND_RAMP", "Ctrl + click: change to a diamond ramp",
            "KIND_ONLY", "No other type for this ramp", "KIND_NONE", "No other type fits here",
            "SIZED_STUB", "{NAME}, this end: {N}", "DRAG_LOOK", "Drag: how far out the mod surveys", "DRAG_LOOK_ONE", "Shift + drag: only this end", "DRAG_STUBS", "Drag: length of this road end", "DRAG_STUB_ALONE", "Shift + drag: curve only this road end", "DRAG_STUB_S", "Shift + drag: S-curve", "DRAG_SIDE", "Drag sideways: curve this side", "LED", "Only this road end moves",
            "SNAPPED", "Connected", "SNAP_HOLD", "Connected. Drag away to release.", "SNAP_KIND", "Different kind of road", "SNAP_ONE_WAY", "Only one direction ends here", "SNAP_SHARP", "Too sharp to connect", "SNAP_LINE", "Not in line, choose Curve", "SNAP_ROOM", "No room to connect", "SNAP_HIGH", "Too high to connect here", "SNAP_LOW", "Too low to connect here",
            "DRAG_BEND", "Drag sideways: curve it", "NO_ROOM", "No more room for this ramp", "SHORTEST", "Minimum length reached", "LONGEST", "Maximum length reached", "DRAG_ALL_RAMPS", "Drag: curve all ramps of this kind", "DRAG_RAMP", "Shift + drag: curve only this ramp", "PULLED", "Tightest curve: {N} m", "SWUNG", "Angle: {N}°", "DRAG_CURVE", "Drag: curve this side", "DRAG_THIS", "Drag: {NAME}",  "DRAG_SPOKE", "Drag sideways: turn", "BEND_SIDE", "Curve: {N} m", "BEND_NONE", "Straight", "BEND_SPLIT", "Two curves", "MISSING", "{N} m too short", "question", "The settings conflict", "place", "Unsuitable location for this type", "locked", "Unlock highways first", "no_city", "No city is loaded", "too_short", "Not enough length", "too_steep", "Too steep",
            "outside", "Too close to the map edge", "in_the_way", "Something in the way", "doubled", "Two two-way highways side by side", "DO_doubled", "Make each one-way, or remove one.", "no_fit", "Does not fit here", "many_legs", "Too many legs", "road_there", "Existing road in the way", "in_air", "Both roads off the ground", "on_walls", "Existing road raised on walls", "DO_on_walls", "Move the interchange or enlarge it.", "too_high", "Too high", "fault", "An error occurred. See the log.",
            "TO_BRIDGE", "Bridge", "TO_TUNNEL", "Tunnel", "TO_DITCH", "Ditch", "TO_RAISED", "Raised land", "TO_GROUND_RAISED", "Ground, other road on raised land", "TO_GROUND_DITCH", "Ground, other road in a ditch", "TO_GROUND_UNDER", "Ground, other road on a bridge", "TO_GROUND_OVER", "Ground, other road in a tunnel",
            "END_BRIDGE", "Bridge, {N} m high", "END_GROUND", "Ground", "END_DITCH", "Ditch, {N} m deep", "END_TUNNEL", "Tunnel, {N} m deep", "END_STEEP", "Too steep. Drag it {N} m further out.", "END_FULL", "Too steep, even at full length", "END_ROAD", "Another road is in the way", "HIGHEST", "Maximum height reached", "DEEPEST", "Maximum depth reached", "BLOCKED_RAIL", "A railway is too close", "BLOCKED_ROAD", "Another road is too close",
            "TO_RAMP_OVER", "Ramp up one level", "TO_RAMP_UNDER", "Ramp down one level", "TO_RAMP_DOWN", "Ramp under all roads",
            "level", "No room on this level", "DO_level", "Try another arrow or a steeper ramp.",
            "order", "No room for this order", "DO_order", "Try another arrow or a steeper ramp.",
            "CLEAN", "Clean up traffic rules", "CLEAN_YES", "Save and clean up", "CLEAN_YES_ONLY", "Clean up", "CANCEL", "Cancel",
            "CLEAN_WARN", "Changes the traffic rules at {N} junctions. Your own rules remain.\n\nThe city is saved first. To undo the changes, load that save.",
            "CLEAN_WARN_CITY", "Changes the traffic rules at {N} junctions of {M} interchanges. Your own rules remain.\n\nThe city is saved first. To undo the changes, load that save.",
            "CLEAN_WARN_KEPT", "Changes the traffic rules at {N} junctions. Your own rules remain.\n\nNo new save is made. The last one from a clean-up is {T} min old. Loading it also undoes everything since.", "CLEAN_WARN_CITY_KEPT", "Changes the traffic rules at {N} junctions of {M} interchanges. Your own rules remain.\n\nNo new save is made. The last one from a clean-up is {T} min old. Loading it also undoes everything since.",
            "CLEAN_WARN_NONE", "Changes the traffic rules at {N} junctions. Your own rules remain.\n\nThe city is not saved first. This cannot be undone.", "CLEAN_WARN_CITY_NONE", "Changes the traffic rules at {N} junctions of {M} interchanges. Your own rules remain.\n\nThe city is not saved first. This cannot be undone.",
            "CLEAN_POINT", "Point at a ramp", "CLEAN_READY", "Clean up {N} junctions", "CLEAN_NOTHING", "No ramps here",
            "CLEAN_CITY", "Whole city", "CLEAN_CITY_HINT", "Cleans up every interchange after your confirmation.",
            "CLEAN_LOOKING", "Searching", "CLEAN_ASKING", "Awaiting your confirmation", "CLEAN_SAVING", "Saving the city", "CLEAN_WORKING", "Cleaning up",
            "CLEAN_DONE", "{N} junctions cleaned up", "CLEAN_KEPT", "{N} retain your own rules", "CLEAN_MISSED", "{N} skipped, unreadable",
            "CLEAN_RIGHT", "Nothing to correct", "CLEAN_NONE", "No interchange found", "CLEAN_CANCELLED", "Cancelled", "CLEAN_UNSAVED", "The save failed. Nothing was changed.", "CLEAN_OFF", "Switch on a traffic rule first",
            "PAST", "The red lines show the last shape.",
            "NEAR", "Drag the points until it fits.", "NEAR_READY", "Clearance OK",
            "DO_HIGH", "Requires {A} m. Increase “Height limit”.",
            "DO_TIGHT", "Increase “{A}” or decrease “{B}”.",
            "DO_BEND", "Decrease “Tightest ramp” or “Tightest loop”.",
            "DO_PILLAR", "No pillar fits. Turn it, or increase “Longest span”.",
            "DO_WEAVE", "Exits too close. Decrease “Entry to exit”.",
            "DO_ANGLE", "Try another crossing angle.",
            "DO_BEND_LESS", "The highways would cross. Use a gentler curve.",
            "DO_STRAIGHT", "Highways must pass through almost straight.",
            "DO_SPOKES", "Roads too close. Turn one, or increase “Size”.",
            "DO_HIGHWAYS", "For highways only. Try a roundabout.",
            "DO_too_steep", "Increase “Steepest ramp”, or find more level land.",
            "DO_too_short", "Try another location or a smaller type.",
            "DO_in_the_way", "Increase “Elevation”, turn it, or move it.",
            "DO_outside", "Move it away from the edge.",
            "DO_no_fit", "Change the sizes or reset them.", "DO_many_legs", "Choose fewer legs.", "DO_road_there", "Place it on vacant land.",
            "DO_in_air", "Turn it, move it or change its size.", "in_air_slope", "Both roads off the ground", "DO_in_air_slope", "Turn the highway across the slope, or move it.",
            "DO_place", "Try another location or type.",
            // What the game itself refuses, see Reason.Game.
            "game_no", "The game cannot build this here", "game_shape", "The game cannot build this shape", "DO_game_shape", "Change a size slightly, or turn it.",
            "bridge_at_ramp", "Bridge starts at a ramp", "DO_bridge_at_ramp", "Move it along the highway.",
            "no_money", "Not enough money", "DO_no_money", "Try a smaller type.", "not_owned", "Outside your map tiles", "DO_not_owned", "Purchase the tile first, or move it.",
            "in_water", "In water", "DO_in_water", "Increase “Elevation”, or try another location.", "too_close", "Too close to another road", "DO_too_close", "Increase “Clearance, existing”, or turn it.",
            "DO_game_steep", "Decrease “Steepest ramp”, or find more level land.", "DO_game_tight", "Enlarge the curves.",
            "apart", "Cannot connect to these roads", "DO_apart", "Drag the road ends away, or select another type.",
            "not_joined", "A road end does not connect", "DO_not_joined", "Drag that road end, or try another location.",
            // A number that doesn't fit, see Wrong.cs.
            "RANGE", "Permitted: {A} to {B}.", "NEAREST", "Nearest value that fits: {A}.", "WAY", "Or change “{A}”.", "WAY_ONLY", "Change “{A}”.", "WAYS", "Or change the values in yellow.", "WAYS_ONLY", "Change the values in yellow.", "LOOKING", "Searching for a value that fits.", "TYPE", "Click to enter a number.",
            "DO_question", "Reset the settings.",
            "HIGHWAYS", "Highways", "HIGHWAYS_HINT", "Lanes, crossing angle, curves and road ends", "RAMPS", "Ramps", "RAMPS_HINT", "Loops, flyovers, outer ramps and ramp ends",
        };

        /// <summary>The switch in the game's options that lets sizes go below those of real roads.</summary>
        public const string kTight = "Allow tight curves", kTightAbout = "Permits interchanges below realistic sizes.";
        /// <summary>The lines on the mod's page in the game's options.</summary>
        public const string kLines = "Performance rendering", kLinesAbout = "Displays thick lines instead of the full preview while you drag. Faster in large cities.";
        public const string kPaint = "Road paint (experimental)", kPaintAbout = "Lane lines, arrows and words as on real highways. Not yet finished. Off: usual markings.";
        public const string kSaves = "Save before clean-up", kSavesAbout = "Without a save, a clean-up of traffic rules cannot be undone.", kSavesNot = "Do not save", kSavesYes = "Save";
        public const string kMinutes = "Minutes between saves", kMinutesAbout = "No new save is made within this time. With 0, every clean-up saves the city.";
        public const string kDeveloper = "Developer tools", kDeveloperAbout = "Adds a window for adjusting how roads and ramps respond to dragging.";
        public const string kTuning = "Tuning window", kTuningAbout = "Displays the window beside the map while you shape an interchange.";
        public const string kRegion = "Road paint region", kRegionAbout = "The style of the road paint. Saved with the city. In the main menu: for new cities.";

        /// <summary>The key, on the same page.</summary>
        public const string kFreeze = "Freeze or unfreeze", kFreezeAbout = "Holds the interchange in position, or lets it follow the pointer again.";

        public const string kCategory = "Instachange Interchanges", kText = "Instachange.TEXT", kSetting = "Instachange.SETTING", kAbout = "Instachange.ABOUT", kPreset = "Instachange.PRESET";

        /// <summary>Ids that stand there twice: the last one would win.</summary>
        internal static IEnumerable<string> Twice() => s_Texts.Where((x, i) => i % 2 == 0).GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key);

        public static bool HasText(string id) { for (int i = 0; i < s_Texts.Length; i += 2) if (s_Texts[i] == id) return true; return false; }

        /// <summary>All texts by the ids that the game's interface asks for.</summary>
        public static Dictionary<string, string> Texts()
        {
            var r = new Dictionary<string, string> { [$"SubServices.NAME[{kCategory}]"] = Name.kShown, [$"Assets.SUB_SERVICE_DESCRIPTION[{kCategory}]"] = "Interchanges shaped to fit their location." };
            foreach (var t in All) { r[$"Assets.NAME[{t.Prefab}]"] = t.title; r[$"Assets.DESCRIPTION[{t.Prefab}]"] = t.text; }
            for (int i = 0; i < s_Settings.Length; i += 3) { r[$"{kSetting}[{s_Settings[i]}]"] = s_Settings[i + 1]; r[$"{kAbout}[{s_Settings[i]}]"] = s_Settings[i + 2]; }
            foreach (var p in Tiles.SelectMany(t => Preset.Of(t.type))) r[$"{kPreset}[{p.name}]"] = p.name;
            for (int i = 0; i < s_Texts.Length; i += 2) r[$"{kText}[{s_Texts[i]}]"] = s_Texts[i + 1];
            return r;
        }
    }
}
