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
        public static readonly Tile Clean = new Tile { name = "Clean up", icon = "clean-up", title = "Clean up traffic rules", text = "Gives an interchange that is in the city already the rules of a new one: every ramp only leads where it is meant to, and ramps give way. The city is saved first." };

        public static readonly IReadOnlyList<Tile> Tiles = new[]
        {
            T(null, "best-fit", "Best fit", "Finds the interchange that suits the place. Point at a crossing of two highways, at a road that crosses a highway, at a junction where more roads meet, at one highway, or at free land."),
            // Two highways that cross.
            T("Turbine", "turbine", "Turbine", "Left turns sweep around the middle in wide curves, one after the other, on few levels."),
            T("Cloverstack", "cloverstack", "Cloverstack", "Two loops and two flyovers. Fewer levels than a stack, and no traffic weaves."),
            T("Stack", "stack", "Stack", "Four flyovers above each other. The most direct left turns, with high bridges."),
            T("Three flyovers and a loop", "three-flyovers", "Three flyovers and a loop", "A loop takes the place of one flyover. Good when one corner has free land."),
            T("Pinavia", "pinavia", "Pinavia", "All traffic runs around one wide ring and nobody has to change lanes."),
            T("Roundabout, three levels", "roundabout-three", "Three-level roundabout", "Both highways run through, and the turns use a large roundabout between them."),
            T("Cloverleaf", "cloverleaf", "Cloverleaf", "Four loops and only one bridge. Cheap, but traffic weaves between the loops. A setting puts roads for that beside the highways."),
            T("Cloverleaf with C-D roads", "cloverleaf-cd", "Cloverleaf with C-D roads", "A cloverleaf with collector-distributor roads: whoever leaves or comes in weaves on a road of its own beside the highway. The highway has only one exit and one entry each way."),
            // One highway ends at another.
            T("Trumpet", "trumpet", "Trumpet", "One highway ends at another. A single bridge and a single loop."),
            T("Trumpet, other way round", "trumpet-other", "Trumpet, mirrored", "The loop takes the traffic that leaves the main highway."),
            T("Semi-directional T", "semi-directional", "Semi-directional T", "One highway ends at another. Two flyovers in place of the loop, all exits on the right. A slider bends it into a Y."),
            T("Evenly split Y", "even-y", "Evenly split Y", "Three equal highways meet, a third of a turn apart. Every ramp leaves and joins on the right. A slider shapes it, from a T to a narrow Y."),
            T("Narrow Y", "narrow-y", "Narrow Y", "A highway splits in two, and still every direction is there: from one arm to the other, traffic goes a long way around on the outside. A slider opens it up to a T."),
            T("Full Y", "full-y", "Full Y", "One highway ends at another. The flyovers use the middle of the main highway, for the straightest way."),
            // A road that crosses a highway.
            T("Diamond", "diamond", "Diamond", "Four ramps to two junctions on a road. Small and cheap."),
            T("Single point (SPUI)", "spui", "Single point", "All left turns meet in one junction with traffic lights. The most compact for a busy road."),
            T("Double roundabout", "double-roundabout", "Double roundabout", "A diamond with a roundabout at both junctions. A slider shapes it into a dogbone."),
            T("Dogbone", "dogbone", "Dogbone", "A double roundabout in one piece: a single one-way road with gentler bends runs around both junctions and over the highway. A slider shapes it back into two roundabouts."),
            T("Roundabout, two levels", "roundabout-two", "Two-level roundabout", "A large roundabout over the highway, which runs through below."),
            T("Partial cloverleaf A", "partial-a", "Partial cloverleaf A", "Loops lead onto the highway, before the bridge."),
            T("Partial cloverleaf B", "partial-b", "Partial cloverleaf B", "Loops lead off the highway, after the bridge."),
            T("Partial cloverleaf A, two ramps a side", "partial-a-two", "Partial cloverleaf, four ramps", "As partial cloverleaf A, without the outer ramps onto the highway."),
            T("Folded diamond", "folded", "Folded diamond", "All ramps on one side of the road, when a river or a railway takes the other."),
            T("Folded diamond, other side", "folded-other", "Folded diamond, other side", "All ramps on the other side of the road."),
            T("Half diamond", "half-diamond", "Half diamond", "Only the two ramps on one side of the road, for half of the directions."),
        };

        /// <summary>The names of a setting and what it does, for the panel.</summary>
        private static readonly string[] s_Settings =
        {
            "joint_angle", "Ramp angle", "Angle at which ramps leave and join a highway. A small one looks smoother and takes more length.",
            "joint_length", "Straight before the bend", "Straight piece of a ramp right where it leaves or joins.",
            "extra_lane", "Extra lane", "Length of the extra lane before an exit and after an entry.",
            "leg_length", "Stub length", "How far the ends of the roads stand out beyond the last lane, bridge or ramp.",
            "leg_to_ground", "Stubs reach the ground", "On: highways come down to the ground before they end. Off: they may end on a bridge, which makes them much shorter.",
            "leg_radius", "Bend to another gap", "How gently the two directions go over to another gap at the end of a new highway.",
            "ramp_slope", "Steepest ramp", "How steep ramps may be.",
            "highway_slope", "Steepest highway", "How steep highways may be.",
            "road_slope", "Steepest road", "How steep the crossing road may be.",
            "clearance", "Height between roads", "From the surface of a road to the road above it.",
            "clearance_existing", "Height over what is there", "The same over roads and railways that pass through.",
            "max_height", "Highest road", "How high roads may be above the ground.",
            "max_cutting", "Deepest road", "How far roads may be cut into the ground.",
            "ditch_sides", "Ditch sides", "How steep the sides of a ditch are. Gentle ones have grass and need more room, steep ones show bare rock.",
            "longest_span", "Longest span", "Longest bridge piece between two pillars.",
            "pillar_gap", "Pillar to road", "From a pillar to the edge of a road below.",
            "least_loop_radius", "Tightest loop", "The tightest bend that a loop may have.",
            "least_ramp_radius", "Tightest ramp", "The tightest bend that other ramps may have.",
            "weave_distance", "Entry to next exit", "Least distance between an entry and the next exit.",
            "outer_radius", "Right turns", "Bend of the right turns.",
            "outer_distance", "Right turns", "How far out the right turns run.",
            "sweep_radius", "Left turns", "Bend of the left turns.",
            "flyover_radius", "Flyovers", "Bend of the flyovers.",
            "left_radius", "Left turns", "Bend of the left turns.",
            "loop_radius", "Loops", "Bend of the loops.",
            "loop_stretch", "Loop length", "Straight piece in the middle of the loop.",
            "cd_roads", "C-D roads", "Roads beside the highways for traffic that leaves and comes in. 0: none, 1: along the first highway, 2: along the second, 3: along both.",
            "cd_lanes", "C-D road lanes", "Lanes of the roads beside the highways.",
            "cd_gap", "C-D road gap", "Strip of land between a highway and the road beside it.",
            "cd_lead", "Highway exit to first ramp", "From where the road beside the highway leaves it to its first ramp, and as far from its last ramp back to the highway.",
            "loop_reach", "Loop offset", "How far the loop lies from the bridge.",
            "loop_start", "Loop offset", "From the crossing to where the loops touch the road.",
            "flyover_lead", "Straight at the flyovers", "Straight piece before and after a flyover's bend.",
            "sweep_lead", "Straight at the left turns", "Straight piece before and after the bend of a left turn.",
            "split", "Exit to split", "From the exit to where a ramp with two lanes splits.",
            "shared_exits", "Shared exits", "On: right and left turns leave through one exit with two lanes. Off: each has its own.",
            "corners", "Loop corners", "Which corners the loops are in.",
            "arms", "Angle of the Y", "Between the two arms. At 180° a T with a highway that runs through, at 120° an even split, and below 90° a narrow Y.",
            "around_radius", "Way around", "Bend of the ramps that lead from one arm of a narrow Y to the other on the outside.",
            "outside", "Both ways outside", "On: between the arms both directions go around on the outside. Off: one of them turns between the arms, which takes less land.",
            "swing", "Swing out", "How far the flyovers first turn away from the highway.",
            "sweep_swing", "Swing out of sweeps", "How far the ramps around the middle first turn away from the highway, where there are flyovers or loops too.",
            "swing_radius", "Swing bend", "Bend of that first turn.",
            "lead", "Straight at the bends", "Straight piece before and after the bends.",
            "spread", "Spread", "How far the two directions of the highway move apart.",
            "reach", "Ramp length", "From the crossing to where the ramps leave and join the highway.",
            "road_distance", "Junction distance", "From the crossing to where the ramps meet the road.",
            "around", "Ramp to loop", "From the loops to where the outer ramps meet the road.",
            "ring_radius", "Ring", "Bend of the roundabouts, or of the round ends of a dogbone.",
            "dogbone", "Dogbone", "At 0% two roundabouts. Above that they open into one one-way road around both, and at 100% it bends most gently.",
            "neck_width", "Neck width", "Between the middles of the two directions of a dogbone where they pass the highway.",
            "ring_roundness", "Ring shape", "From a square ring at 0% to a full circle at 100%.",
            "ring_size", "Ring size", "From the middle to the sides of the ring.",
            "entry_radius", "Roads in and out", "Bend of the roads into and out of the ring.",
            "turn_radius", "Left turns", "Bend of the left turns into and out of the middle.",
            "slip_radius", "Right turns", "Bend of the right turns.",
            "road_over", "Road over the highway", "On: the road crosses above. Off: it crosses below, with the junction on the ground.",
        };

        private static readonly string[] s_Texts =
        {
            "ALL_SETTINGS", "All Settings", "ALL_SETTINGS_HINT", "Open the workshop with every size of this interchange, and drag the sizes on the map",
            "VARIANT", "Variant", "VARIANT_HINT", "Other solutions for the same place", "PREVIOUS", "Previous", "NEXT", "Next",
            "ROTATION", "Rotation", "ROTATION_HINT", "Right click turns by 45°. Hold the right button and move to turn freely.", "SIDE", "Side", "SIDE_HINT", "Which side of the highway the new one goes to",
            "PREFER", "Prefer", "compact", "Little land", "flow", "Gentle bends", "low", "Low bridges",
            "SNAP", "Snapping", "SNAP_ROADS", "Use the highways that are there", "SNAP_ENDS", "Join open highway ends nearby",
            "TRAFFIC", "Traffic rules", "TIDY", "Only intended turns", "TIDY_HINT", "Every ramp only leads where it is meant to: no turning round, no crossing from one ramp to another. With the Traffic mod it is set lane by lane, otherwise with the game's forbidden turns.",
            "REALISTIC", "Right of way", "REALISTIC_HINT", "As in most countries' traffic law: ramps give way, and traffic on a roundabout goes first. This needs the Traffic mod. Without it, ramps that end across a road get traffic lights. Traffic Manager adds light phases and lower speeds in bends.",
            "THROUGH", "Through road", "THROUGH_HIGHWAY", "Highway: two one-way roads", "THROUGH_SINGLE", "Two-way highway: one road with a lane in each direction. It parts in two for the interchange and closes again behind it.", "THROUGH_AVENUE", "Avenue: a normal two-way road. It parts in two for the interchange and closes again behind it.", "AVENUE_LANES", "Avenue lanes",
            "LANES", "Lanes", "LANES_HINT", "Lanes in each direction of new highways", "HIGHWAY_LANES", "Highway lanes", "ROAD_LANES", "Road lanes", "ROAD_LANES_HINT", "Lanes in each direction of the road that crosses the highway", "SPOKES", "Spokes", "SPOKES_HINT", "How many roads meet here. Drag the end of a road sideways on the map to turn it. Where roads meet already, the interchange takes them as they are.", "ANGLE", "Crossing angle", "ANGLE_HINT", "Angle between the two roads", "GAP", "Middle gap", "GAP_HINT", "Between the two directions of a new highway",
            "BEND_FIRST", "Bend of highway 1", "BEND_SECOND", "Bend of highway 2", "BEND_THROUGH", "Main highway bend", "BEND_ENDING", "Ending highway bend", "BEND_HIGHWAY", "Highway bend", "BEND_ROAD", "Road bend",
            "BEND_HINT", "Radius of the curve that this road follows through the interchange. In the middle of the slider it is straight; to either side it bends that way. To bend one side alone, pull the end of the road sideways on the map.", "STRAIGHT", "Straight",
            "PLACE", "Place", "shape", "Shape", "joints", "Ramp ends", "legs", "Highway ends", "slopes", "Slopes and heights", "limits", "Limits",
            "FIXED", "Set by you, also for the next interchange. Click to let the solver choose.", "FREE", "The solver chooses. Click to fix this value.", "HELD", "Stays while you change others. Click to keep it for the next interchange too.",
            "SIMPLE", "Simple", "SIMPLE_HINT", "The few settings that matter most, and those that you have set yourself", "ADVANCED", "Advanced", "ADVANCED_HINT", "Every setting",
            "AUTO", "Auto change all", "AUTO_HINT", "On: with each setting you change, the others change too, to what suits best. Off: they stay as they are.",
            "REACH", "Fits from {A} to {B} while the others stay", "HOLDS", "Does not fit while the other settings stay", "OTHERS", "Let the others change", "RESET", "Reset all", "BUILD", "Build", "CLOSE", "Close",
            "SIZE", "Size", "SIZE_HINT", "Makes the whole interchange smaller or larger. Sizes that you have fixed in the workshop stay.", "SIZE_FIXED", "Set by you. Click to let the solver choose.", "HIGHEST", "Highest road", "TIGHTEST", "Tightest ramp", "PRICE", "Price",
            "SEARCHING", "Looking for a solution", "BETTER", "Looking for a better solution", "READY", "Ready to build", "POINT", "Point at a highway or at free land", "PIN", "Click the map to choose the place", "BUILT", "Built",
            "WEAVES", "Traffic weaves between the ramps", "STEEPER", "Some roads are steeper than your limit", "ZONED", "Homes and workplaces that make way: {N}",
            "SIZED", "{NAME}: {N}", "SIZED_ONE", "{NAME}, only this ramp: {N}", "DRAG_ALL", "Drag to change every ramp of this kind. Shift + drag changes only this one. Hold Ctrl for small steps.", "DRAG_ONE", "Drag to change only this ramp",
            "KIND_LOOP", "Ctrl + click makes this ramp a loop", "KIND_FLYOVER", "Ctrl + click makes this ramp a flyover", "KIND_SWEEP", "Ctrl + click makes this ramp sweep around the middle", "KIND_RAMP", "Ctrl + click makes this loop a plain ramp",
            "KIND_ONLY", "This ramp has only one kind here", "KIND_NONE", "No other kind of ramp fits here",
            "SIZED_STUB", "{NAME}, only this end: {N}", "DRAG_STUBS", "Drag to change the length of every road end. Shift + drag changes only this one.", "DRAG_STUB", "Drag to change only this road end",
            "DRAG_BEND", "Pull it sideways to bend this side of the road. Bend the two sides differently for an S.", "DRAG_SPOKE", "Pull it sideways to turn this road to another direction.", "BEND_SIDE", "Bend of this side: {N} m", "BEND_NONE", "This side is straight", "BEND_SPLIT", "Two bends", "MISSING", "{N} m too short", "question", "These settings do not work together", "place", "This place does not suit", "locked", "Unlock highways first", "no_city", "No city is loaded", "too_short", "Too little length for the ramps", "too_steep", "Too steep here",
            "outside", "Too close to the edge", "in_the_way", "Something is in the way", "no_fit", "Does not fit here", "too_high", "Higher than you allow", "fault", "Something went wrong. The log says what.",
            "TO_BRIDGE", "Click to raise this road onto a bridge over the other one", "TO_TUNNEL", "Click to put this road in a tunnel under the other one", "TO_DITCH", "Click to dig a ditch for this road, open to the sky, with the other one on a bridge over it", "TO_GROUND_DITCH", "Click to put this road on the ground, with the other one in a ditch under it", "TO_GROUND_UNDER", "Click to put this road on the ground, with the other one on a bridge over it", "TO_GROUND_OVER", "Click to put this road on the ground, with the other one in a tunnel under it",
            "TO_RAMP_OVER", "Click to raise this ramp over one more road, the others stay", "TO_RAMP_UNDER", "Click to lower this ramp under one of the roads that it passes over, the others stay", "TO_RAMP_DOWN", "Click to lower this ramp under every road that it crosses, the others stay",
            "level", "This ramp does not fit on this level", "DO_level", "There is no room to climb so high or to come down again. Click an arrow of this ramp to try another level, or allow steeper ramps.",
            "order", "The roads do not fit in this order", "DO_order", "The ramps have no room for it here. Click an arrow to try another order, or allow steeper ramps.",
            "CLEAN", "Clean up traffic rules", "CLEAN_YES", "Save and clean up", "CANCEL", "Cancel",
            "CLEAN_WARN", "This changes the traffic rules and lane connections of {N} junctions of this interchange. Junctions where you have set rules yourself stay as they are.\n\nThe city is saved under a new name first. To undo the clean-up, load that save.",
            "CLEAN_WARN_CITY", "This changes the traffic rules and lane connections of {N} junctions at {M} interchanges, in the whole city. Junctions where you have set rules yourself stay as they are.\n\nThe city is saved under a new name first. To undo the clean-up, load that save.",
            "CLEAN_POINT", "Point at a ramp of an interchange", "CLEAN_READY", "Click to clean up {N} junctions", "CLEAN_NOTHING", "No ramps near this road",
            "CLEAN_CITY", "Whole city", "CLEAN_CITY_HINT", "Clean up every interchange of the city. You are asked first, and the city is saved before anything changes.",
            "CLEAN_LOOKING", "Looking for interchanges", "CLEAN_ASKING", "Waiting for your answer", "CLEAN_SAVING", "Saving the city first", "CLEAN_WORKING", "Cleaning up",
            "CLEAN_DONE", "{N} junctions cleaned up", "CLEAN_KEPT", "{N} had rules already and stay as they are", "CLEAN_MISSED", "{N} could not be read and stay as they are",
            "CLEAN_RIGHT", "Every junction is right already", "CLEAN_NONE", "No interchange found", "CLEAN_CANCELLED", "Nothing was changed", "CLEAN_UNSAVED", "The city could not be saved, so nothing was changed", "CLEAN_OFF", "Turn on at least one of the two traffic rules",
            "PAST", "The red lines show the last one that could be drawn.",
            "NEAR", "This is the closest that it comes to fitting. What the game does not take is red. Drag the points on the map until it fits.", "NEAR_READY", "The game takes it, although it breaks one of your limits", "NEAR_CLICK", "Click to shape it until it fits",
            "DO_HIGH", "A road has to rise {A} m here, and you allow {B} m. Raise “Highest road”, or lower “Height between roads”.",
            "DO_TIGHT", "“{A}” is tighter than “{B}” allows. Raise the first or lower the second.",
            "DO_BEND", "There is room for a bend of {A} m, and you ask for {B} m. Lower “Tightest ramp” or “Tightest loop”, or choose a larger ramp size.",
            "DO_PILLAR", "A bridge has no place for a pillar over {A} m. Raise “Longest span”, or lower “Pillar to road”.",
            "DO_WEAVE", "Entries and exits come too close together. Lower “Entry to next exit”, or change the sizes.",
            "DO_ANGLE", "This type needs another angle between the two roads.",
            "DO_STRAIGHT", "One highway has to run almost straight through a two-level roundabout, and two through a three-level one. Choose another type, or a Pinavia, where every highway may end.",
            "DO_SPOKES", "Some roads lie too close together. Turn them apart, or use a larger roundabout.",
            "DO_HIGHWAYS", "Only highways can meet at this type. Choose a roundabout for normal roads.",
            "DO_too_steep", "The roads have no room to climb over each other. Allow steeper ramps, or choose flatter land.",
            "DO_too_short", "The ramps need more free highway, or the road more length without side streets. Choose another place or a smaller interchange.",
            "DO_in_the_way", "A road or railway that is there cannot be crossed. Choose another place or turn the interchange.",
            "DO_outside", "Choose a place further from the edge.",
            "DO_no_fit", "These sizes leave no room for all ramps. Try other values, or reset them.",
            "DO_place", "The highways here do not suit this type. Point at another place or pick another type.",
            "DO_question", "Reset the settings and try again.",
        };

        /// <summary>The line on the mod's page in the game's options.</summary>
        public const string kLines = "Performance rendering", kLinesAbout = "While you drag a point or move a slider, the interchange is drawn as thick lines at their real heights instead of the game's preview. That saves the game work. When you let go, the usual preview comes back and shows in red what does not fit.";

        public const string kCategory = "Instachange Interchanges", kText = "Instachange.TEXT", kSetting = "Instachange.SETTING", kAbout = "Instachange.ABOUT";

        public static bool HasText(string id) { for (int i = 0; i < s_Texts.Length; i += 2) if (s_Texts[i] == id) return true; return false; }

        /// <summary>All texts by the ids that the game's interface asks for.</summary>
        public static Dictionary<string, string> Texts()
        {
            var r = new Dictionary<string, string> { [$"SubServices.NAME[{kCategory}]"] = "Instachange", [$"Assets.SUB_SERVICE_DESCRIPTION[{kCategory}]"] = "Interchanges that are worked out for the place where you build them." };
            foreach (var t in Tiles.Append(Clean)) { r[$"Assets.NAME[{t.Prefab}]"] = t.title; r[$"Assets.DESCRIPTION[{t.Prefab}]"] = t.text; }
            for (int i = 0; i < s_Settings.Length; i += 3) { r[$"{kSetting}[{s_Settings[i]}]"] = s_Settings[i + 1]; r[$"{kAbout}[{s_Settings[i]}]"] = s_Settings[i + 2]; }
            for (int i = 0; i < s_Texts.Length; i += 2) r[$"{kText}[{s_Texts[i]}]"] = s_Texts[i + 1];
            return r;
        }
    }
}
