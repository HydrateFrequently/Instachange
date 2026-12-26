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
| Click with a new interchange, or the key H | freezes it in place, with its points to drag. It never builds: that is what the Build button in the panel is for. H again, or "Unfreeze", lets it follow the pointer again. H also works with the pointer over the panel and can be changed on the options page | nothing | owner |
| Drag a white point | sets a size | all ramps of that kind | owner |
| Shift + drag a point | sets a size | only that one | owner |
| Drag a ramp or loop anywhere | the whole ramp reshapes smoothly, with no sudden change of bend | only that ramp | owner |
| Shift + drag a ramp or loop | all of it moves, and its ends slide along their roads | only that ramp | owner |
| Ctrl + drag | the same, ten times finer | as above | proposed |
| Drag a road end | the end follows the pointer: in and out sets its length, sideways swings the whole road, both at once | that road | owner |
| Drag the point halfway along a side of a road | bends that side | only that side | owner |
| Click an arrow | one level up or down | only that road or ramp | owner |
| Ctrl + click a ramp's point | next ramp type that fits | only that ramp | owner |
| Right click, or hold and move | turns the interchange | all of it | proposed |
| Click beside the points, once frozen | nothing | nothing | proposed |
| Rest on a slider | shows on the map what it changes | nothing | owner |

- **A double click counts as one click** (owner, 26 December 2026), for arrows, points, buttons and the key alike. A press within a quarter of a second of the last one, at the same place, does nothing (the time is proposed). A second click on purpose counts. A new click asks `InterchangeTool.Counts` first, and a new button in the panel uses `click`, not `set`.
- **What slows the player down is bad, what makes it easier for everyone is good** (owner, 26 December 2026). Hold every new gesture and every waiting time against this.
- Nothing moves until the pointer is 6 pixels from where the button went down (owner).
- Each slider has a − and a + for one step (owner). Held for half a second they run on, and stop as soon as the button is let go or the pointer leaves (proposed).
- No further keys without the owner's yes. H is the only one of our own.
- **Shift means "this ramp by itself, all of it".** What a drag changes depends on what is held, and the text at the pointer says it before the drag:

  | Held | Drag | Shift + drag |
  |---|---|---|
  | a white point on a ramp (a size) | that size, for all ramps of the kind | that size, only for this ramp |
  | the ramp itself, away from its points | bends only this ramp | moves only this ramp, as a whole |

- **Clean map** (owner, 26 December 2026): at rest only the road ends have points. What the pointer is at lights up and shows its own points and arrows, nothing else. A new point or arrow says in `Pointed` what it belongs to.
- **While dragging:** only the point that is held (yellow), one number, and dashed lines for how it was.
- A ramp brought back close to where it was is as before.
- Swinging, the bend points, the clean map, the one panel and the sizes that give way are written and tested outside the game, but not in a build yet.
- A free road end pulled to within 40 m of an open end of the same kind of road joins it, end to end only for now (owner). Joined, it keeps its point and stays through small pulls; 80 m in any direction, shorter included, frees it, and then it swings again (owner; the distances are proposed). It takes a longer pull to come loose than to join, so that it doesn't flicker. The road becomes an S where it needs one, and the interchange as a whole doesn't turn while an end is joined. The text at the pointer says "Connected", or why it can't connect. Written and tested outside the game (PR 38).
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
| yellow, on the map | what is being changed now | proposed |
| white, yellow, red numbers in the panel | as usual, beyond that but allowed, beyond the maximum. Yellow and red have a "!" too | owner |

Shades come from the original game's UI, not from its mods.

## Where a setting lives

| Place | What belongs there |
|---|---|
| Tiles | one for each shape that players know by name. Shapes joined by a slider share one type and its settings, like double roundabout and dogbone |
| The panel, Simple | snapping, preferences, rotation, number of roads, lanes, overall size, at most three main sizes of the type (`Sheet.Few`) and the height limit, plus everything the player has set |
| The panel, Advanced | the same panel, made taller. Everything from Simple stays where it is, and all other settings join it in their groups: place, shape, traffic rules, ramp ends, road ends, slopes and heights, limits |
| Map | the same values as in the panel, set by hand |
| Options page | only what concerns the computer, such as performance rendering |

There is one panel, beside the tiles (owner, 26 December 2026). "Advanced" expands it upwards, and the upper part scrolls.

- The rows of Simple never move. What comes and goes stands above them: messages, and in Simple what the player has set.
- Nothing stands there twice. A new setting goes into one of the groups of Advanced; into Simple only through `Sheet.Few`.
- One button at the top right says where it leads, "Advanced" or "Simple"; Undo and "Reset all" stand at the left (owner).
- Freezing, shaping and building never need Advanced (owner).
- At the bottom: grade, bend, height and price of what came out, then Freeze or Unfreeze, and Build. A result and a limit never share a name: "Height limit" is what the player allows, "Height 15 m" is what came out. "Size" is always the longest way across.
- **A number that has a limit is always shown, and its colour says the rest** (owner): white as usual, yellow beyond that but allowed, red beyond the maximum, and then it can't be built. No sentence says it again; what is usual and what is the maximum stands in the hint (`Caution.Value`). The maximum is what the player has locked, or else the end of the slider.

## Undo

One button, left of "Reset all". No key and no redo. While you shape, it takes back the last change; slider moves within 1.5 seconds count as one change, and freezing or unfreezing counts as a change too. With nothing placed, it takes back the last interchange that was built, with the old roads, the land and the money. It is grey when there is nothing to take back. A new setting or gesture has to go through `Set` in InterchangeTool, then undo knows it by itself.

"Variant" goes for a type that the player picked: it finds nearly the same sizes again (the owner found it redundant, 26 December 2026). It stays only with "Best fit", where it goes through other types that fit, as "Other solutions".

## What changes, and what is remembered

- **Sizes, in the panel and on the map:** one setting changes and the others stay, unless "Auto change all" is ticked (owner). When it no longer fits, the others give way, only as much as needed, and what the player has set stays (owner). That goes for sliders, points, bends, road ends, turning and arrows alike, also while something is dragged. While the same setting moves back, the others go back too. Only when that isn't enough does the nearest shape show in red. A new setting gets this by itself (`Put` in InterchangeTool, `Choice.Again`).
- **Preferences, number of roads and overall size** work out a new design, so the sizes may change.
- **All of a kind:** the value is kept for the next interchange.
- **Only one ramp, road or end:** it belongs to this interchange, and the next one starts without it.
- **Way back:** each change to a single part is listed in the panel and can be put back there (proposed, not built).

## Words

- **Simple words, and few of them** (owner, 26 December 2026). A label, not a sentence: "Caution, traffic weaves", not "Traffic has to change lanes here". A number where there is one: see the colours above. "Clearance OK", not "The game takes it, although it breaks one of your limits".
- One line says one thing, and no two lines contradict each other. When the interchange can be built, there is no advice, only cautions.
- What can't be built: what is wrong in two or three words ("Too steep"), then what to do ("Raise “Steepest ramp”, or try flatter land.").
- A hint says only what the label doesn't. 90 letters at most, also for tiles. The test "tool: texts are short" checks this.
- "Your limit" only for a limit that the player has locked: "Over your limit: Steepest ramp". Beyond the usual limits it is a caution (`src/Tool/Caution.cs`). A plan beyond a locked limit is shown but can't be built (the coordinator's choice, the owner can change it).
- "Road end", not stub, leg or highway end.
- "Instachange chooses", not "the solver chooses". Players don't know the solver.
- One name for one thing, in panels, hints and tiles. Look through `Catalog` before adding a text.

## Open questions for the owner

- **Chaining interchanges:** the owner wants to freeze one as complete and go on with the next. Proposed: frozen ones stay plans on the map that a click opens again, and one button builds them all.
- **A mode for players who can't hold a button, aim exactly or tell colours apart:** the owner wants it later, once the UI works well (26 December 2026). Written, in no build yet: a click picks up a point and the next one puts it down.
- **A road end that meets a highway from the side** needs an interchange there. The owner put this off.
