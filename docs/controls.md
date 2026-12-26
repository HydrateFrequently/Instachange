# How players control Instachange

Every feature uses the same few gestures, colours and places for settings. A new feature picks from these lists and invents nothing of its own. "Owner" marks what the owner of this repository decided; "proposed" is Claude's and can still change.

**The measure is the owner's first concept:** one leg swings from side to side, and every ramp reshapes itself live around it. Grab the road itself and everything follows. The map comes first; panels, keys and marks are for what a hand on the map can't do, and nobody should need them for a first interchange.

## Before you build anything that a player sees or touches

Answer these in the pull request:

1. Can the player do it by pulling the road itself? If not, which other gesture from the list does it use?
2. Does it change all of a kind, or only one?
3. Where does its setting live, and is it in Simple or Advanced?
4. Which colour and which existing words does it use?
5. How does the player put it back?

If this document has no answer, ask the owner before building. When a rule changes, change it here in the same pull request.

## On the map

| Gesture | What it does | Changes | From |
|---|---|---|---|
| Click with a new interchange | places it, with its points to drag. The Build button beside it builds it (not built yet: today the click builds) | nothing | owner |
| Drag a white point | sets a size | all ramps of that kind | owner |
| Shift + drag | sets a size | only that one | owner |
| Ctrl + drag | the same, ten times finer | as above | proposed |
| Pull a road end sideways | the road follows to where it is pulled: it bends, or its leg turns | only that end | owner |
| Click an arrow | one level up or down | only that road or ramp | owner |
| Ctrl + click a ramp's point | next ramp type that fits | only that ramp | owner |
| Right click, or hold and move | turns the interchange | all of it | proposed |
| Rest on a slider | shows on the map what it changes | nothing | owner |

- No further keys without the owner's yes.
- A road end that has snapped to an open end of another road keeps its point. Small pulls do nothing; pulled far enough in any direction, shorter included, it comes loose and swings like a free one (owner; not built yet: today it has no point). Pulled close to an open end, a free one snaps to it (proposed). It takes a longer pull to come loose than to snap, so that it doesn't flicker between the two.
- Where an existing highway simply runs on through the interchange, its ends have no point (proposed).
- Every point and arrow says at the pointer what it does.
- A Ctrl + click counts only while the pointer has not moved. A drag that has begun never switches a ramp's type.

## Colours

| Colour | Meaning | From |
|---|---|---|
| sections in blue or red | the game accepts or refuses them; we draw no marks of our own for that | owner |
| dashed lines, blue and orange | highway and arterial road, only until the preview appears | owner |
| arrows | blue bridge, green ground, light brown ditch, brown tunnel (`Solid.Color`) | owner |
| white | a point to drag | proposed |
| yellow | what is being changed now | proposed |

Shades come from the original game's UI, not from its mods.

## Where a setting lives

| Place | What belongs there |
|---|---|
| Tiles | one for each shape that players know by name. Shapes joined by a slider share one type and its settings, like double roundabout and dogbone |
| The panel, Simple | snapping, preferences, rotation, number of roads, lanes, overall size, at most three main sizes of the type (`Sheet.Few`) and the highest road, plus everything the player has set |
| The panel, Advanced | the same panel, made taller. Everything from Simple stays where it is, and all other settings join it in their groups: place, shape, traffic rules, ramp ends, road ends, slopes and heights, limits |
| Map | the same values as in the panel, set by hand |
| Options page | only what concerns the computer, such as performance rendering |

There is one panel, beside the tiles (owner, 26 December 2026). "Advanced" expands it. Not built yet: today there is a small panel, and "All Settings" opens a second window with Simple and Advanced. The code calls that window the workshop; players should not see that word.

"Variant" goes for a type that the player picked: it finds nearly the same sizes again (the owner found it redundant, 26 December 2026). It stays only with "Best fit", where it goes through other types that fit, as "Other solutions". Not built yet.

## What changes, and what is remembered

- **Sizes, in the panel and on the map:** one setting changes and the others stay, unless "Auto change all" is ticked (owner). When it no longer fits, the others give way, only as much as needed and without a jump. What the player has set stays (owner; not built yet: today arrows and bends let all others go once, and size sliders refuse). Only when that isn't enough does the nearest shape show in red.
- **Preferences, number of roads and overall size** work out a new design, so the sizes may change.
- **All of a kind:** the value is kept for the next interchange.
- **Only one ramp, road or end:** it belongs to this interchange, and the next one starts without it.
- **Way back:** each change to a single part is listed in the panel and can be put back there (proposed, not built).

## Words

- **Simple words, and few of them** (owner, 26 December 2026). A label, not a sentence: "Caution, steep grades", not "Some roads are steeper than your limit". "Clearance OK", not "The game takes it, although it breaks one of your limits".
- One line says one thing, and no two lines contradict each other. When the interchange can be built, there is no advice, only cautions.
- What can't be built: what is wrong in two or three words ("Too steep"), then what to do ("Raise “Steepest ramp”, or try flatter land.").
- A hint says only what the label doesn't. 90 letters at most, also for tiles. The test "tool: texts are short" checks this.
- "Your limit" only for a limit that the player has locked: "Over your limit: Steepest ramp". Beyond the usual limits it is a caution (`src/Tool/Caution.cs`). A plan beyond a locked limit is shown but can't be built (the coordinator's choice, the owner can change it).
- "Road end", not stub, leg or highway end.
- "Instachange chooses", not "the solver chooses". Players don't know the solver.
- One name for one thing, in panels, hints and tiles. Look through `Catalog` before adding a text.

## Open questions for the owner

- **Swing, bend and unsnap at one point:** pulling a road end sideways can't mean all three. Proposed: the end point only says where the leg goes (length, swing, and a firm pull unsnaps it), and a second point in the middle of the leg bends it, also while it is snapped. A snapped leg meets the other road in line, so it becomes an S where one curve isn't enough. A highway that runs through keeps the bend at its end. The owner wants to look at this after the first play test. Don't build either before that.
