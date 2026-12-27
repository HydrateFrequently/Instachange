# Handover: from solver to mod

Updated on 25 December 2026 for whoever works in this repository. "The owner" is the owner of this repository. Their wishes below were given while the solver was made.

The solver was made inside [Subcontractor](https://github.com/HydrateFrequently/Subcontractor), a mod with an AI agent for Cities: Skylines II. **It is about to be taken out there, and Instachange becomes its only home.** Subcontractor's next version, 0.5.0, doesn't work without Instachange.

## The two goals

1. **First: a mod that answers Subcontractor.** Subcontractor 0.5.0 waits for it. It has to load in the game, read the place from the city and return finished roads. It needs no window and no tool of its own. [interface.md](interface.md) says exactly what.
2. **Then: a tool for players.** The owner wants the solver to become something a human can use, "with a sleek UI that integrates seamlessly" into the Cities: Skylines II experience: a tool for building interchanges while building a city.

## What is here

| Where | What |
|---|---|
| `src/Solver/` | the solver. It came from Subcontractor's commit `be8f2c9` (full number in `src/Solver/COPIED_FROM`); since then it only gained `Settings.Generals` and `Solver.Types`, and each plan carries the name of its type |
| `src/Api/` | the interface for other mods, without game types: `Question` reads the JSON, `Place` reads the city, `Finished` turns a plan into roads, `Solving` puts it together |
| `src/Tool/` | the player's tool without game types: `Catalog` has the tiles and all texts, `Choice` the settings, `Aim` what the pointer means, `Planner` searches through `Api` and finds the marks, `Trials` decides which of the plans is shown after the game's word on each, `Drawn` is a plan with its handles, `Reason` says what to do when nothing fits. Then `Planner.Near` is the plan that comes nearest: it is shown like any other, so the game marks in red what it does not take. `Caution` says in a few words what is unusual about a plan that the game takes, and names a limit only when the player has locked it: such a plan is shown and can't be built (`InterchangeTool.Buildable`) |
| `src/Mod/` | the only code that knows the game: `Mod` is loaded by it, `MainThread` runs the reading on its main thread, `City` reads, `Menu` adds the tab (it must do so just before the game sets up new prefabs, or the tab never shows), `InterchangeTool` is the tool, `Definitions` writes the preview, `Panels` talks to the UI |
| `src/UI/` | the one panel beside the tiles, one `.mjs` without a build step, its `.css` and the icons |
| `tests/` | the solver's test outside the game, most cases of the test in the game, and `Api/` for the interface |
| `src/Test/` | a test that runs in the game by itself, only in a build of its own: [testing.md](testing.md) |
| `reference/` | Subcontractor's code around the solver, only to read: [what is what](../reference/README.md) |
| [interface.md](interface.md) | what Subcontractor calls, and how one mod depends on another |
| [solver.md](solver.md) | how to call the solver |
| [game.md](game.md) | what the game does with the result, and the test results |

The mod answers other mods, and players use it through a tab of their own in the road menu.

A longer design document with drawings is at https://claude.ai/artifact/TkCtk6QuQdT6JtfZyrnHno (private to the owner).

## How far it is

| | State |
|---|---|
| Solver outside the game | All tests pass on this copy |
| Seen in the game (commit `2d8be0f`) | 378 of 389 interchanges accepted, 4 refused, 7 without a solution. 31 were really built |
| Everything after `2d8be0f` | **Not seen in the game** |
| Preview, build and undo | Work in Subcontractor; here only to read, in `reference/` |
| Mod with the interface for Subcontractor | Built on 25 December 2026, against game version 1.7. Its tests pass outside the game, with a made-up city. Loaded in the game on 25 December 2026: the owner placed interchanges and changed settings with it |
| Tool for players | Written on 25 December 2026: tab, preview, one panel. Its decisions are tested with a made-up city, and its panels were drawn by the game's own UI files in a browser. **Never loaded in the game** |

Newer than the last test in the game, so all of it **not seen in the game**:

- **Single point interchange (SPUI),** a hard requirement of the owner: about 153 × 501 m at a right angle with the usual settings and 120 tries. It comes with traffic lights and turn bans, which the mod has to set.
- **Smaller layouts** for turbines, cloverstacks and stacks, because the search starts from sizes that are known to be good. At a right angle a turbine is now about 610 m wide, or 480 m when it is asked to be small.
- **Pillars and joints:** two posts under two-lane bridges, no pillars on the Pinavia's ring, joints higher up on hills.
- **Service interchanges** leave the highway on the ground.
- **Settings** that were ignored or crashed now work or say why not (`shared_exits`, `corners`, `least_loop_radius`).
- **A fault in one type** no longer stops the others, and a Pinavia on a highway that ends too soon says so. When nothing fits, the reason tells the nearest miss.

[game.md](game.md) says what to look at first when this version gets into the game.

## Open in the solver

- **Missing types:** windmill, hybrid, braided, diverging windmill and double trumpet don't exist. See the next section.
- Two parallel ramps can't share one two-way road, a trick the owner likes.
- All loops of an interchange share one radius, and so do all flyovers. That is why the Full Y, the Pinavia and the T only work near a right angle.
- It looks at random and finds a good answer, not the best. The result still depends on `seed`.
- It doesn't go on from a near miss. Where legs join highways nearby, many types miss by 1 to 20 m.
- `compact` doesn't lead to the smallest one: steeper roads are only tried when nothing else fits, or when `ramp_slope` and `highway_slope` are set higher.
- Tunnels only for one of the two through roads, when `layers` asks for it. It doesn't see buildings or power lines.
- **Avenues as through roads** (service interchanges only): the avenue stays one road, and only a type that doesn't fit on it parts it into two highways without sidewalks. The stretch must have no side streets. A crossing of two avenues that is there can't be replaced, and streets with one lane each way and avenues with a tramway are refused.
- **The road that is there stays** (the owner's rule, 26 December 2026: "it should read the lanes and road type that is there and build the interchange. If i set the number of lanes diffrently with the slider the highway should change accordingly"). In the tool the lanes slider begins at what is there, and `Choice.Moved` says whether the player has moved it. Not seen in the game yet: ramps that join a two-way highway or an avenue directly.
- Where a pair of one-way roads becomes a two-way highway, that place itself can't be replaced: an interchange on either side has to end before it.
- An existing highway must be free of other junctions on the stretch that is replaced. One that ends here can only be joined at its open end.
- An interchange that exists can't be replaced by another in one step.

What is open in the game is at the end of [game.md](game.md).

## Decisions for the owner

1. **Which missing types should be built?** There is a [plan](https://claude.ai/artifact/UYA648dw7zFPSB4iY8gm6Q) (private to the owner). The SPUI came first; the owner put all others off until later. They will be built here or not at all. The plan's order:
   1. the small ones: windmill, two more partial cloverleafs (the dogbone is built);
   2. (the diverging diamond is built);
   3. two ramps on one two-way road, then the double trumpet;
   4. wider angles for the Full Y, Pinavia, T and roundabouts;
   5. side roads beside the highway, and ramps that cross over each other;
   6. highways that swap sides: diverging windmill, braided, hybrid.
2. **How small may a SPUI get?** The road passes 11 m above the highway. With 8.6 m, like the one the owner uses as a model, and short extra lanes, it gets about 475 m long. Whether the game takes 8.6 m is one of the tests in `reference/src/BenchSpui.cs`.
3. For the tool: which junction comes first (new highways, or an existing crossing), and whether a player can choose the road types.

## What the owner wants from an interchange

- **Variability is the key.** Fitting the interchange to the place is the edge over existing mods. Every setting should stay reachable, and all types are wanted.
- **Heights** like the game's own interchanges: on the ground, raised where needed, refused only when too steep. That is the default, not a fixed rule.
- **Joints:** the highway gets one lane more, and the ramp leaves or joins at the node where it goes back. A short straight piece first, then the real curve. Ramp and highway have the same height there and slope the same way by the same percentage.
- **Ramp angle** about 15 degrees by default, and a setting. The solver never goes narrower by itself.
- **Pillars** beside the road or between the two directions, never on a road. Pieces may get shorter or longer for that, but the planned curve stays.
- **No weaving** where it can be avoided. Two ramps may share a two-lane exit that splits later.
- **The gap** between the two directions can be set for each leg.
- **Roundabouts:** where a road meets a highway the ring is a one-way street; between two highways it is a one-way ramp or highway.
- **Space decides the size,** but never so compact that it isn't realistic.
- **Looks:** without other mods it must be good enough to look at and not feel bad. The game's own interchanges are the model.
- Railways and roads may pass through without connecting.

## What that means for the player tool

Wished by the owner:

- A preview with the game's own blueprint roads, not drawn lines.

- **No empty areas in the panel** (owner, 27 December 2026; not seen in the game yet). Its size stays fixed for Simple and for Advanced. The text stands between "Reset all" and the button for Simple and Advanced, four short lines at most, and the numbers and the price beside Unfreeze and Build, so neither has a line of its own. Everything in it is one step smaller than in the game's own panels.
- **Rows of one height** (owner, 27 December 2026; not seen in the game yet): every row of the panel is 24rem high, and all that one can click in it, down to the numbers and Build, is as high as a check box, 17rem. In Advanced all settings stand together below the buttons, those of Simple first; the buttons move up then, which the owner chose. The text beside "Reset all" may run into the middle of the row below. A number beyond the usual is yellow, without a sign.
- **Two tabs** (owner, 27 December 2026; not seen in the game yet): one for the highways and their crossing, one for loops, flyovers, right turns and the other ramps. `HIGHWAYS` in Instachange.mjs lists the solver's settings of the first tab, and a new setting is in the second one if it isn't listed there. "Auto change all", "Size" and "Height limit" count for all and stand above the tabs. As many settings of the open tab as have room (`kRows`) stand below the tabs, in Simple and Advanced alike, and Advanced shows the others below them, so that no type needs to scroll. A yellow dot on the other tab says that the advice speaks of a setting there.
- **One panel**, beside the tiles; Advanced makes it taller, and its settings follow below those of Simple (owner, 26 December 2026). A click places the interchange and never builds: then it stays, has its points, and the Build button builds it. A click beside the points does nothing; Unfreeze, or the key H, lets it follow the pointer again, and Freeze or H does what the click does (`OptionsPage.Freeze`, can be changed in the options). `InterchangeTool.Placed` says which of the two it is. Above the settings stands what comes and goes, so that nothing moves under the pointer. "Size" is the longest way across, and "Height limit" is what the player allows; how high it came out stands at the bottom.
- **A double click counts as one click** (owner, 26 December 2026), on the map, in the panels and for the key, so that a hand that shakes doesn't take a road up two levels or take two interchanges back. `Once` has the rule: a press within a quarter of a second of the last one, at the same place, does nothing, and neither does one in the very next frame. New clicks in the tool ask `InterchangeTool.Counts` first; new buttons, ticks and locks in the panel use `click`, and sliders use `set`. Written, not tested and not seen in the game yet.
- **Small things that make it calmer** (owner, 26 December 2026; written, not seen in the game yet): a point or ramp moves only once the pointer is 6 pixels from where it was pressed. Each slider has a − and a + for one step (`Nudge`); held for half a second they run on, five steps a second, until the button is let go or the pointer leaves (the coordinator's choice, the owner can change it). One run is one step for Undo. Yellow and red numbers have a "!". What is said about a ramp that has no other type stays until the next change.
- Once placed, one setting changes and all others stay. **Where that doesn't fit, those that the player hasn't set give way, only as much as needed** (owner, 26 December 2026; not seen in the game yet): for sliders, points, bends, road ends, turning and arrows alike, also while something is dragged. `Choice.Again` goes from step to step: first by up to a fifth, then a half, then anywhere, and the solver stays as near as it can (`[from, near, to]`, docs/interface.md). While the same setting moves on they go back as soon as they can (`Choice.By`). When nothing helps they stay, and the nearest shape shows in red. A new setting needs nothing for this: `Put` in InterchangeTool does it. Two marks on each slider show how far it can go while they do (also with "Auto change all" ticked, where a value past a mark makes the others follow), and "Auto change all", off at first, lets the others follow. The owner asked for this after the first test on 25 December 2026. The lanes of the highway and of the road that crosses it, the angle, the gap and the bends have no marks: each look at another one reads the city again.
- **Nothing on the map moves back and forth while the solver works** (owner, 26 December 2026; not seen in the game yet). Four rules: road ends stay where they are shown until the change is over (`Choice.AskOn`, `Plan.Rest`); once a shape is on the map only finished answers are drawn, not each better one on the way (`calm` in `Planner.Start`); when a size doesn't fit, the shape that is shown is tried before others give way, and its bridges stay (`Choice.Again`); a point pulled further than anything fits goes back to the last shape that did (`Return` in InterchangeTool). The price is that road ends can hang in the air during a drag and move once at its end. Only a shape that has come to rest can be built (`Settled`).
- Pull a ramp anywhere, and the whole ramp reshapes smoothly, with all of its kind; with Shift only that one (until 27 December 2026 Shift moved the whole ramp). Asked for by the owner on 26 December 2026, together with a clean map: points show only for what the pointer is at. Arrows did too at first, see below.
- **A point that is pulled goes where the mouse is, as far as anything fits** (owner, 27 December 2026, on a build in which a pull remembered its shapes and stopped early: "much more unresponsive now"). `Follow` asks for one size after the other, always from the sizes of the shape that was grabbed. That build kept the shapes of a pull, showed a jump only once the next size needed it too, and stayed at the last size that fits: more of its pulls ended short. A change to pulling goes in only when pulls follow the mouse at least as far and as quickly as before, measured with `tests/trial`.
- **Quick pulls** (owner, 27 December 2026, with a recording: "solving lags behind much more", worst "when i let go"; not seen in the game yet). The owner pulls a Turbine's flyover by 270 m in half a second and lets go. Where a size doesn't fit, `Gives` first asks for the newest place of the mouse, before other sizes give way for one that it has left, and right turns that can't go along are laid anew with any radius. Then sizes give way: first one alone (`first_fit`, answered in hundredths of a second, mostly enough), and only then all together. Where the mouse rests and nothing fits there, places between that and the last one that fitted are asked for, half of the way each time (`Nearer`), so that a quick pull comes as far as a slow one. Measure pulls like these too, not only slow ones of 60 m: a build can pass those and still feel slow. Off with "Quick pulls" in the tuning window (`Calm.s_Quick`).
- **At most one second after letting go** (owner, 27 December 2026: "we can't have 8 second solving pauses", "bump it to one second", "it's good if we can reach 500ms"; not seen in the game yet). `Calm.Limit` is a time on the clock, so it is as long on a slow computer, which gets less far in it. When it is over, the search ends and the last shape that fitted stays (`Late` in InterchangeTool). It counts for pulls on the map, not for sliders, and not for the time that the game takes to check the shape. "Longest wait after letting go" in the tuning window changes it, and 8 s is off.
- **The outline at the mouse** (owner, 27 December 2026: "Yes, add the outline"). What is pulled is drawn at the mouse at once as thin lines, before the solved shape comes (`src/Tool/Outline.cs`). The first version bent the old shape, and at a road end that was wrong (seen in the game the same day: the outline showed a bend, and the highway turned). Now it is the solver's own sketch: `Solver.Sketch` lays the roads with the sizes of the question, without heights and checks, in 1 to 20 ms, one after the other as the mouse moves. So at rest it lies on the solved shape: a highway turns about the crossing with both legs, with Shift only that leg bends, and flyovers, right turns, rings and pulled ramps go where they will go. A highway is drawn as far out as its end is pulled, or, when it is only turned, as far as its end lies in the newest shape. Points of extra lanes have none, because no road moves. Where not even a sketch can be drawn, the old shape bends as before (`Outline.Bent`). Where something else has to give way the solved shape can lie elsewhere. The outline stays until the solved shape lies there or the search has ended, and fades in 0.25 s. With a plain pull only the ramp that was taken has it, not the others of its kind. Test: "the outline lies on the solved shape". Off with "Outline at the mouse" in the tuning window.
- **Tries on the way** (owner, 27 December 2026: "i kinda need to find a middle ground"). "Show tries up to" in the tuning window draws a shape that is not finished yet when no road in it moves further than so many metres. At 0, as at first, only finished ones are drawn.
- **Highway ends glide** (owner, 27 December 2026: "if we can just get the biggest jumps under control our uses might have less jumpscares"; not seen in the game yet). The open end of a road that lies 20 m or more from where it lay (`Glide.kLeast`) goes there in about 0.4 s, while something is pulled and after it is let go. Mostly that is an end that comes down to the ground once a pull is over. Only what is drawn glides: the pull never waits for it, and the Build button works once it has arrived. An end that is pulled itself stays at the pointer. The numbers are Claude's choice.
- **What was pulled stays when it is let go** (owner, 27 December 2026: "speed, predictability, responsiveness"; not seen in the game yet). On the way a shape with steeper slopes than usual is taken (ramps up to 9 %, highways up to 6 %), and `Choice.Stays` takes it at the end as well. Before, other sizes gave way then for gentler slopes, and right turns jumped to another place. The number of the slope is yellow. With a slider sizes still give way for gentler slopes.
- **Right turns go along** (owner, 27 December 2026: "right hand turn do not get authority to affect other values", and what no longer fits has to be fixed "in a way that doesn't start jerking or oscillating"; not seen in the game yet). While an interchange is being shaped, its right turns keep their shapes and go along with the roads that they join (`right_turns`). One that no longer fits goes to the nearest place that has room, at most 50 m away, and nothing else moves for it. Where there is none, or nothing fits with them, the same question is asked without them (`Choice.Again`), and they are laid anew before any other size gives way. So a pull never ends at a right turn. At rest, one that went elsewhere goes back to where it was once there is room again.
- With the pointer on a setting in the panel, the map shows in green which stretches it changes, asked for by the owner on 26 December 2026. `Touched` compares the plan with the same one where only that setting differs a little, so new types and settings need nothing. A limit that changes nothing here lights up what it is about, such as the highest stretch or the loops.
- Two sliders in the Advanced view bend the two new highways, asked for by the owner on 25 December 2026. They set `bend_radius` and `second_bend_radius` (docs/interface.md), counted as 1 / radius so that straight is in the middle. The sharpest bend is 500 m, about 700 m for types with flyovers and 1,000 m for the Pinavia (`Choice.MostBend`). When a bend does not fit with the other sizes held, those that the player has not fixed follow once, as with the arrows: a turbine hardly bends otherwise.
- An own Instachange tab in the road menu. The owner chose this from three drawings on 25 December 2026.

Suggested by Claude, not decided by the owner:

- Turning the interchange by hand with the mouse.
- Pointing at a highway or a crossing, and the tool reads the angle, lanes and gap from what is there.
- Pointing at a normal road up to 150 m from where it crosses a highway, or at the highway up to 90 m from there: the interchange takes the place of that crossing (`Aim.Crossed`, `src/Api/Street.cs`). Best fit then looks through the types for a road. Asked for by the owner on 26 December 2026. Not seen in the game yet.
- Pointing at two highways that cross on the same level: the interchange takes the place of their junction too (`Mainline.Through`). The cross can be drawn short, with loose ends, just to show where the roads go: the new highways then go on past it, about 1.2 km at most. Asked for by the owner on 26 December 2026. Not seen in the game yet.
- Pointing at a junction of three to eight roads on one level, at least one of them a highway: the tool reads the direction, the type and the lanes of each leg and shows a roundabout or a Pinavia in its place (`src/Api/Star.cs`, `Aim.Many`). A "Spokes" setting does the same on empty land, three to six legs, and pulling a leg's end sideways turns that leg. Only free legs turn: never one that lies on a road that is there (the owner, 26 December 2026). Asked for by the owner on 26 December 2026. Not seen in the game yet. Claude's choices: the legs added to a roundabout on empty land are normal roads, those of a Pinavia highways; with exactly four spokes all stays as before, so there a pulled end bends the road.
- The next best type or variant at one key, because the search is random and tastes differ.
- Sliders made from `recipe.knobs`. A value the player sets is fixed; the rest stays free.
- The solver's reason in plain words when nothing fits, at the place it names.
- The price, and a warning about buildings that would go, before the click.

The main difficulty is speed. Simple types answer in tens of milliseconds. A stack or turbine took 10 to 20 seconds for a good search and takes one or two since 26 December 2026 (see [solver.md](solver.md), "How long it takes"). Not measured in the game yet. A way to handle that:

1. While the mouse moves, solve only the chosen type, with few tries and small ranges around the last sizes. Drop a solve that is out of date through `stop`; it is only asked between tries.
2. Show the last plan that fitted until the next one is ready.
3. When the mouse rests, search longer and let the preview improve (`seen`).
4. Check with the game's own preview, which is the final word, before the click builds.

## Order of work

The mod for Subcontractor. **Steps 1 to 5 are done**, 6 and 7 are next:

1. A project file that compiles `src/Solver/**` into `Instachange.dll`, with a class that implements the game's `IMod`. `reference/CityMcp.csproj` is an example that builds without the game's own project template.
2. `Api.Version` and `Api.Describe`. With them, Subcontractor can already find the mod.
3. `Api.Solve` for new highways on free land: `at` and `heading_deg`, no legs. A diamond first.
4. Existing highways, legs that run into open ends, and roads that pass through.
5. Refusals with codes, and `diagnostics`.
6. A test of both mods together in the game, with Subcontractor's batch. It has 409 interchanges by now, because the SPUI was added; the last run had 389. So compare by the name of the case, not by totals. It is also the first time that everything newer than `2d8be0f` is seen in the game.
7. Publishing on Paradox Mods, **before** Subcontractor 0.5.0, which needs the number of the page. The owner decides when.

The tool for players:

8. Preview and build: **written, not seen in the game.** Undo, asked for by the owner on 26 December 2026: see docs/game.md, "Undo".
9. The tool: point, preview, build: **written, not seen in the game.**
10. The panels: **written, not seen in the game.** What to look at first is below.
11. Its own test batch in the game, from the files in `reference/`.

### What to look at first in the game

- Does the tab stand after Intersections, with 23 interchange tiles and the one that cleans up, and does it unlock with the highways?
- The Y: does the game take an evenly split and a narrow one, from 25 to 180 degrees with the slider, also with traffic on the left? Do the places where all of a highway goes over into two ramps look right?
- **Arrows at single ramps, asked for by the owner on 26 December 2026:** each ramp that crosses other roads has them about halfway, where it is highest. A click takes it over or under one more road (`level@...`) and the others keep their levels. The sizes are held first; where the level does not fit with them, those that the player has not set give way once, as with the arrows of the highways. A level belongs to the interchange that is being shaped, like the sizes of one ramp. They are 0.7 times as large as those of the highways. Where many ramps cross, as in a stack, are there too many of them, and can each be told from its neighbour?
- One ramp on another level (`level@...`): does it rise evenly to its middle, and do its ends stay on the road?
- Does a city that was saved with the mod load without it? The tab and the tiles are prefabs.
- Is the preview smooth while it follows the pointer? It is written again up to 20 times a second (`kStep` in `InterchangeTool`), with 100 roads or more.
- Does a drawn star of three, five and six legs give way to a roundabout, with every leg joined to the road further out? Does each leg turn when its end is pulled sideways, and does the ring stay free of lights?
- Do the price, the warnings and the traffic lights of a single point interchange come out right?
- Do the panels look the same in the game's own browser? The check used Chromium with the game's files, but without its fonts.
- Do the handles follow the pointer? A drag counts metres away from the middle, which is only near the true size.
- The arrows are solid since 26 December 2026, as the owner asked, and since the owner saw them in the game they look like the arrow over a building of the original game that is levelling up (`LevelingBuilding.svg`): broad and flat, with round corners, a bright rim and a fill that gets darker downwards. They come up like the icons over buildings, with a jump in 0.6 seconds, and then swell a little (`Solid.Size`; how fast the game's icons do that is in a shader and was guessed). Their colours: blue leads onto a bridge, green onto the ground, also into a ditch, and brown into a tunnel. Under the arrow, always at the same place so that nothing moves, is a sign with the same rim and fill, as the owner asked: a deck on three pillars for a bridge, \__/ for a ditch, a square that is open at the bottom for a tunnel, and nothing for the ground. `Solid.cs` piles them up from flat bars, because the overlay draws nothing else in chosen colours with shading. Do they look solid in the game, from low and from straight above, and are they fast enough (about 290 bars each)? Do they stand clear on both roads, beside the crossing? A click takes a road from tunnel to ground to bridge or back, and the other one makes way. First the sizes are held; when nothing fits so, they are let go once.
- Does a highway in a tunnel come out as one, with the other road on the ground above it?
- **Ditches (`layers` 5 and 6), asked for by the owner on 26 December 2026:** a step between the ground and a tunnel, with a green arrow. "Land sides" goes from 15 to 55 degrees and starts at 25, because the owner wants gentle sides by default. To see in the game: Does it take the plan, and is the road above a real bridge? Do the sides come out as set, without steps beside the road? From which angle on is there rock? What happens to houses and trees on the slope? Is the land under the other end of the ditch level with the road?
- **Raised land (`layers` 7 and 8), asked for by the owner on 26 December 2026:** a step between the ground and a bridge. The road lies on a bank, and is a bridge only where it passes over another road. Green is Claude's choice, because the land changes, as for the ditch. The slider is the same one, now called "Land sides". To see in the game: Does it take the plan? Are the banks as steep as set, without steps, and does the land stay clear of the road below the bridge? Do the ends of the bridges look right? What happens to houses and trees under the bank?
- **After the owner's first look at ditches in the game (26 December 2026: they work "quite well", but the grades were too steep and the end result can't be seen before building):** When an arrow only fits with steeper slopes than usual, the sizes that the player hasn't set give way, as with every other change (`Choice.Again`). When that doesn't help either they stay as they were, with the caution. And the preview shows the land in its new shape (`LandViewSystem`, docs/game.md "The land in the preview"). To see in the game: Is the land drawn in its new shape, and does it follow while something is dragged? Does it show through the roads anywhere, or flicker? Is it gone when the tool is put away, and does the built ditch look like the preview?
- Do the interchanges at a road stand with each of its four sizes (`roadLanes`: 1 to 4 lanes in each direction)? The posts under a two-lane, six-lane and eight-lane road are read from the game's files and were never seen. From six lanes on, a partial cloverleaf A at 120 degrees and a B at 60 find no place for a pillar, and a single point on a slant goes below the highway or needs a wider gap.
- Do the green stretches lie on the roads and not in them, also on bridges and in tunnels, and do they stay while a slider is dragged?
- When the game refuses a better plan, does the last one that it took come back (`Trials`)? A refused one shows for about five frames, at most once while the search goes on and twice at its end. When the game takes none, the tool looks again up to two times with other numbers. Every refusal stands in the log with its sizes: use those lines to teach the solver what the game refuses.
- Where an avenue parts for an interchange (single point between two avenues, and an avenue over a two-lane highway): do the lanes run on straight, does the node stay without traffic lights, and does a crosswalk stand there? Does the new piece of avenue at each end look right, and can a road be drawn on from it?
- Do the traffic rules come out as in [movements.md](movements.md)? With the Traffic mod, look at the right turns of a single point in its Lane Connector Tool, then at a diamond's junctions, and whether the lanes stay after saving and loading. With Traffic Manager, look at the phases of a diamond and the speed signs. Do both junctions of a diamond show one group with three phases, does the second follow the first, and do cars that turn onto a ramp wait in their own lane without stopping those behind? Then once without both mods.
- The tile that cleans up, on a copy of a city: does the warning come first, is the save in the list under its new name, also when an autosave is running, and does a junction that was set by hand stay? Do the lines show the right ramps? How long does the game stand still when the whole city is read?
- Does "Through road" in the panel offer highway, two-lane highway and avenue, and does pointing at an avenue that is there choose it by itself?
- Does the panel stand beside the tiles with all of it on the screen, also in Advanced and with a larger text size? Does a click only place, Build build, Does H freeze and unfreeze, also over the panel? Does the upper part scroll? Does the panel open in the simple view, and does every setting that a refusal speaks of show up there? `Sheet.Few` picks the simple settings of a type.
- Does Shift + drag take a point of a size? The game may keep a click with Shift for itself, so `InterchangeTool.Drag` reads the mouse button directly then. Only that ramp may change: a loop or flyover that grows can still push the outer ramp around it, and where two ramps split they move together. In a turbine the outer ramps have hardly any room of their own. Where the ramp has no more room it stops, no other size gives way for it (`Choice.Single`; test "Shift moves one ramp alone", every type), and "No more room for this ramp" stands beside the pointer (`InterchangeTool.Stopped`): does that line come and go calmly?
- **The rule of symmetry** (owner, 27 December 2026: "these rules are extremly important for the user, concistency"): an interchange never becomes uneven unless the player asks for it. Only Shift + drag moves one ramp or road end alone. A plain pull moves all of its kind by as much, also those that were changed alone before, and the difference stays. That holds for the white points (`Choice.Drag`; test "a plain pull moves all of its kind", every type and every kind of point) and for a ramp that is taken itself (`Choice.TakeRamp`, `Alike`; test "a ramp that is pulled takes its kind along"). Both tests belong to every build. The arrows for the levels and Ctrl + click for another kind of ramp are choices for one ramp, as Shift is, and stay as they are. Moving a whole ramp has no gesture any more; the solver still can (`Choice.TakeWhole`).
- Ctrl + click on the point of a loop, a flyover, a sweep or a plain ramp of a diamond gives that ramp its next kind (`Choice.Switch`). Ctrl + drag stays the drag in small steps: it counts as a click only while the pointer has not moved by 6 pixels. Does the game let Ctrl + click through, does the hint under the pointer fit beside the other one, and does "No other kind of ramp fits here" come when nothing does? With flyovers and sweeps the search took 1 to 5 seconds in the cloud.
- Beside the pointer stands one line for each action, the key first, in the same order at every point and ramp (`Hints.Of`, owner, 27 December 2026). A ramp or road end with a size of its own says so in the line "Drag". Not seen in the game yet: do up to six lines, the price included, stand clear of the points?
- When nothing fits, does the game draw the plan that comes nearest, with the failing sections red? A click places it like any other, and the Build button builds it, when the game takes it. The solver is stricter than the game in some things (slopes, heights, bends, weaving), so a plan can be all blue and still break a limit; the panel says so then.
- Do the points at the road ends change the length of every end, and with Shift only of one? They exist at open ends and at ends that join an open end of another road, not where a highway that is there goes on.
- **Joining road ends, asked for by the owner on 26 December 2026:** pull the end of a new road to within 40 m of the open end of another one (`Snap.kSnap`). If both are the same kind of road and a leg can bend into it, it joins, the preview shows the connection and the text at the pointer says "Connected". Otherwise that text says why not. Pulled 80 m away in any direction, shorter included, it comes loose (`Snap.kLoose`). Do these distances feel right? Does the game take the joint, also between two interchanges that are both built by the mod? Highways with other numbers of lanes meet 2 m beside each other for each lane of difference: does that look right? While an end is joined, the interchange doesn't turn. The owner wants only end to end for now: an end that meets a road from the side is for later.
- **Shift + drag at a road end bends that leg alone** (owner, 27 December 2026: "with a shift+click drag i want the behaviour we had in 0.1.0 where you could drag the stump out and connect it to another road"; not seen in the game yet): `Choice.Lead`, `Snap.alone`. The leg follows the pointer in length and direction, from where the interchange no longer needs it, and the rest stays. Near an open end it joins without turning the interchange, up to 60 degrees apart instead of 40. Within 10 m of its road it is straight again. Undo, reset and letting go of the leg length put it back. Without Shift the road swings as before, and all ends get longer together, the bent one too. Not for the arms of a Y, more than four legs, and highways that are there. A two-way highway changes more than this leg when it joins, because it has to come down to the ground at both ends. Is the end where the pointer is, and does it feel right? Ends that meet a road from the side are still for later.
- **Squares with the classic variations of a type** (owner, 27 December 2026: "icons for presets of classical variations of a particular interchange"; not seen in the game yet) lie at the lower left of Advanced, on the tab "Highways". `Preset` has the list, three to eight for a type, only shapes that the solver makes today. A click (`Choice.Take`) replaces every size of the shape, also locked ones and ramps pulled alone; lanes, angle, curves, limits, flip and road ends stay, and one undo brings all back. The one that it is now is lit. Cloverleaf and C-D roads share a list, and so do Double roundabout and Dogbone; there a click can light the other tile. The icons are the solver's own shapes: run `tests/presets/run.sh` after a change to the list or to the solver, and it draws them anew. For traffic on the left and after Flip they are turned (`Preset.Mirror`). To make room, "Only intended turns" and "Right of way" share a row and the title "Place" is gone.
- After a handle is let go the plan before stays in sight until the new one is there, now also on highways that exist. Does that flicker?
- While a point is dragged the tool asks one question after the other (`InterchangeTool.Follow`), always for the newest place, and shows each answer. The solver takes 3 to 40 ms for most types and about 100 to 300 ms for Cloverstack, Stack, Turbine and Three flyovers (measured in the cloud on one processor). How long the game takes to read the place and to draw a new preview is not known. Is it smooth, does Ctrl slow it down, and does Shift + Ctrl work?
- Pulling the end of a road sideways swings the whole road through the crossing (`Choice.Swing`, the angle). Its bend has a point of its own, halfway out on each side (`Drawn.Bends`), so both sides can make an S. Only free ends swing. Is it easy to pull an end straight out without swinging it?
- **All arrows always show, about half as large as at first, each at a fixed place** (owner, 26 December 2026, after arrows hid and moved while the pointer went to them). They hold their place through a click, the search and the new plan, and the one that can go no further is grey (`Steady`). From further away they shrink on the screen, but less than the roads do, on one smooth curve without bumps that the owner chose from a graph (`Solid.Scale`). An arrow takes the click before what lies behind it, and lights up its road.
- **What overlaps slides apart when the camera rests, and holds until it moves again** (owner, 27 December 2026, after white points lay on the arrows of a narrow Y; not seen in the game yet). `Apart` works on the screen: while the camera moves everything is at its true place; after 0.1 s of rest what lies closer than `kGap` slides to its place in 0.2 s, or at once when frames are slow. The owner's rule for the directions: a pair of arrows goes down as a group, a point goes along the road that it changes, and where that leads towards another thing it goes straight out of the crowd. Just enough, no thin lines. The same view always gives the same places: nothing is remembered from before. While the solver works nothing goes along with its shapes; afterwards what no longer fits moves once. Points are drawn over arrows and take the click there, and halfway between two things a click takes neither. When you add something that can be clicked on the map, add it to `Apart.Of`, and take places from `Stands`, not from `h.at`.
- At rest only the ends of the roads have points. **All roads near the pointer show their points together** (owner, 26 December 2026, after a point that was lit had kept the one beside it from showing), and a road that the pointer was on keeps them while it is on its way to one (`Steady.Show`). The nearest point takes the click and lights up (`Pointed.Take`). Points that would lie on each other move apart along their roads (`Drawn.Handles`), and the texts beside the pointer go to a side where they cover none (`Aside`).
- Dragging a ramp anywhere bends all of it smoothly, and all of its kind alike, with Shift only that one (`Choice.TakeRamp`, `Pull.cs`). Brought back to within 4 m it is as before. Dashed lines show how it was. Does the preview keep up? In the cloud most answers took about 0.1 s, a Stack up to 3.7 s.
- The junctions of a diamond or single point slide along the road, and extra lanes can be made longer at their ends: those before exits and those after entries each by themselves.
- "Allow tight bends" on the same page lets sizes go below realistic ones (docs/solver.md, "Tight bends"). Does the game take the smallest ones, and can cars drive them well? The test group `tight` builds each.
- "Performance rendering" on the mod's page in the options (`OptionsPage`) draws lines in place of the preview while a point is dragged or a slider moves. Is the page there, does it keep the value after a restart, do the lines lie at the heights of the roads, and does it help?

## Building and loading a mod

Building was tried with this repository, loading was not.

- **Needed:** the .NET SDK, and the game, because the mod is compiled against the DLLs in its folder `Cities2_Data/Managed`.
- **Build:** `dotnet build -c Release -p:ManagedPath="<that folder>"`. Without it, Steam's usual folder on Linux is taken. The result is `bin/mod/`: the DLL, `Instachange.mjs`, `Instachange.css` and the folder `instachange` with the icons.
- **Load:** put all of `bin/mod/` in a folder of its own under `Mods` in the game's data folder, then start the game. On Windows that data folder is `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II`; with Steam on Linux it lies under `steamapps/compatdata/949230/pfx/drive_c/users/steamuser/`.
- **Pitfall:** the game loads every folder next to it whose name starts with `Mods`, so a backup there gets loaded too.
- **Log:** `Logs/<name of the logger>.log` in the same data folder.
- Ask the owner before installing anything in their game.

## Rules to keep

- **Solver changes are made only here.** Nothing is copied from or to Subcontractor any more. The script that used to do that is gone.
- **Never break the interface.** Subcontractor stops working for every player when `Api.Version` is one that it doesn't know. Add names, don't change them.
- **Keep game code out of `src/Solver/`.** That is why the solver can be tested without the game.
- **Keep the solver compilable with `mcs`:** no local functions, and no `foreach` over tuples that are taken apart.
- **Run `tests/run.sh` after each change of the solver.** It takes 13 to 17 minutes on 4 processors. **Run `tests/api.sh` after each change of the solver or of `src/Api/`**, about a minute.
- **`tests/trial/run.sh` compares how much moves** when points are pulled outside the game, on made-up land: with `OLD=` a folder of an earlier version against this one. `tests/trial/sum.py` sums it up.
- **Keep game code out of `src/Api/` too.** What it needs from the game goes through `ICity`.
- **No case files from real cities in this repository:** they hold the terrain of a player's city.
- **Say what was seen in the game and what wasn't.** A preview that the game accepts is weaker proof than a road that was built.
