# The game side

What a mod has to do around the solver, and what is known about the game. It comes from [Subcontractor](https://github.com/HydrateFrequently/Subcontractor), a mod that built the solver's plans in the game until version 0.5.0. File names below are copies in [`reference/src/`](../reference/README.md), only to read: they are mixed with Subcontractor's own needs (an AI agent, permissions, logs).

For the first step, the mod that answers Subcontractor, only steps 1 to 4 of the next section are needed. Preview, build, undo and lights matter for the player tool.

Game version it was tested with: 1.7.0f1.

## What the part between solver and game does

Subcontractor's version is `SolveInterchange.cs`.

1. **Read the place** on the main thread: the ground, the water, the roads and railways nearby, and the highways to build on. Everything becomes plain numbers with the crossing at 0,0.
   - Ground: a grid of heights, 40 m apart, out to 1,400 m. Over water it uses the water surface plus 3 m.
   - Roads and railways nearby (600 m around by default) become `site.through`, except tunnels deeper than 8 m and the highways that are part of the interchange.
   - An existing highway becomes a `Highway` with `stays = true` and its real heights in `middle.y`.
2. **Take the limits from the road types** (`GameLimits.cs`, from `NetGeometryData` and the pillar prefabs): longest bridge piece, pillar width, clearance, road widths. Then apply the player's settings.
3. **Solve on another thread.** Never on the main thread: see the times in [solver.md](solver.md).
4. **Turn the plan into roads:** `Trim`, `new Pieces(plan)`, then one game road for each `Bit`.
   - Existing highways are replaced from node to node, so `Trim` gets a function that moves each end to the next real node.
   - Where traffic keeps left, the site goes in mirrored and `Pieces.Mirror()` turns the result back.
   - Road types: the highway's own type, the same with more lanes, a one-lane ramp, and wider ramps where two share one. A roundabout needs a one-way road.
5. **Show, build, undo:** see below.

## Preview and build

Subcontractor writes the same definitions as the game's own road tool and lets the game do the rest (`Courses.cs`, `Emit`, and `AgentToolSystem.cs`). So the preview, the price, the checks, the bridges and the joins are all the game's own.

For each road, one entity with:

- `CreationDefinition`: the road prefab, a random seed, and the flag `SubElevation`. Without that flag the new roads cost nothing.
- `NetCourse`: the exact Bézier curve and its two ends. An end that joins an existing node names that node in `m_Entity`.
- `Updated`.

Things that are easy to get wrong:

- **Heights.** By default the game lets a road follow the ground. To keep it exactly on the curve, set the start's `m_Elevation` to the road type's elevation limit and the end's to minus that limit.
- **Lanes that run straight on.** Where a road gains a lane or splits, the curve ends beside its node. `m_Position` of the end is the node, and `m_Curve` keeps the real end of the curve.
- **All in one step.** Emit all roads together, with the removal of the old highway in the same step. Roads join where their nodes are at the same place.
- **Joining nodes.** Subcontractor turns `NodeReductionSystem` off while its own preview is up. Otherwise the game merges new roads with old ones, and undo can no longer tell them apart.

The preview is ready a few frames after the definitions are written. Errors then appear as icons on the temporary roads. `applyMode` decides what happens next: `None` keeps showing it, `Clear` takes it away, `Apply` builds it.

Subcontractor borrows the game's tool slot for a few frames at a time (`Turns.cs`), because the player usually has another tool open. **A player tool doesn't need that:** it is the active tool, as the road tool is, and can keep its preview up all the time.

While the solver searches, Subcontractor looks for a better plan every 0.4 s and shows it as the game's own preview.

## Undo

Subcontractor keeps its own list (`Undo.cs`, `Restore.cs`):

- Before building, it notes each road that will go: type, curve, upgrades, and the places and elevations of its nodes.
- Undo removes what was built and builds the old roads again from those notes, free of charge.
- Undo left nothing behind in 31 of 31 test builds.
- **Zoned buildings in the way are demolished and don't come back.** The solver doesn't see buildings. The game's preview marks them, so a tool can count them and warn before the click.

The player's tool has an undo of its own, one button for both cases. **Written on 26 December 2026, not seen in the game yet.**

**While an interchange is being shaped** it takes back the last change (`src/Tool/Steps.cs`). Before each change `Choice.Keep()` copies every field, together with the place and the plans that were shown, so the very same shape is back at once. A slider that moves is one change. A new field in `Choice` needs nothing more; a test fails when it is of a kind that can't be copied.

**With nothing placed** it takes back the interchange that was built last, up to 20 of them, until another city is loaded (`src/Mod/UndoSystem.cs`):

- Right before the build it notes the old roads with their nodes, heights above the land, upgrades and trees, what was set at the nodes that stay, the zoned cells nearby, the places of the land that a ditch or raised land changes, and what the game charges (the sum of `Temp.m_Cost`, as `ToolApplySystem` counts it).
- The built roads are found again by where they run (`src/Tool/Former.cs`), because the game and the player split and join roads. What was joined with a road outside is cut at the node where the interchange began.
- Removal and old roads are one step, shown to the game first. When the game refuses it, everything stays, and the panel says so. The old roads have no `SubElevation`, so they are free. `DitchSystem` gives them the heights above the land that they had, so a bridge is a bridge again.
- The money comes out even: the game's own refund and what is added make up what was paid.
- Six frames later come the settings at the nodes that stayed, trees, and zones. Land that somebody has changed since stays.
- `NodeReductionSystem` is off while the tool is in use, as in Subcontractor. All the same, in the test of 26 December 2026 the game joined new highway with the old one next to it, or moved their node. Undo then took the whole long road away, and the old neighbour, which the plan had not replaced, was never noted: that left a hole. So the note now also takes in old roads that the game itself takes away or moves (`UndoSystem.Changed`). **The fix has not been seen in the game yet.**

What doesn't come back: demolished buildings, rules that the player had set on the old roads with Traffic or Traffic Manager, and stops and lines on them. There is no redo.

## Medians

The [Median Controller](https://github.com/Brainiume/MedianControllerRepo) mod (MIT licence, assembly `RoadGrass`) gives medians other surfaces and end caps, connects them through junctions, and lets the player draw some. **Written on 26 December 2026 from its source at ceaa691, not seen in the game yet.**

- Reading roads works with it. For a road with another surface it puts a copy in place of the road's composition (`Composition.m_Edge`), with the same width and lanes. Its other entities have no `Edge`.
- It knows a road by its entity, and forgets everything about it when the road is deleted, moved or gets another prefab. Connections and medians with two points also go at both nodes of that road, even between roads that stay. An interchange replaces whole roads, so without help all of this was lost far outside of it, and an undo did not bring it back.
- So `src/Mod/MedianKeeper.cs` notes its rows right before building, and puts them back six frames after building and after an undo, on the roads of the same type that lie there then (`src/Tool/Medians.cs`). What has no such road any more stays gone.
- That mod has no interface for others. All its settings are lists on the city entity, which it also saves. The rows go there, and three of its fields and one method make it read them again, as after loading. These are looked up by name and checked first. After an update that changes one of them, that mod is left alone and the log says so.
- The corners of a drawn median can hang on lane lines. After a move to another road they stay at their place instead.
- Not kept: the older overrides for the road's edge that only its beta versions could set.
- Subcontractor has its own undo and doesn't do this yet.

## What the game refuses

The last test run in the game was on 25 December 2026 with Subcontractor 2d8be0f. **What came after that has not been seen in the game;** see the end of this file.

| Result | Run before (525e851) | Last run (2d8be0f) |
|---|---|---|
| Interchanges asked for | 389 | 389 |
| Accepted | 354 | 378 |
| Refused by the game | 28 | **4** |
| No solution from the solver | 7 | 7 |

- 31 of the accepted ones were really built, the other 347 were previews. For all 31, the game's own path finder gets from every end to every other, no pillar stood on a road, and undo gave back all of the old road. One had a fault: a Pinavia with a kink of 15 degrees and a bend of 104 m in its highway.
- All 80 at other angles, all 40 on curved highways and 16 of 20 on hills were accepted. 7 of the 378 only with the solver's second to fifth plan.
- The four that were refused: a Pinavia with a ring radius of 200 m (pillars on the ring), a stack and a three-flyover type on a hill (folded joints), and a Full Y with a power pylon in the way.
- An AI agent also used this build in a real city on the same day. It built a network with a cloverstack of 525 × 563 m, and later replaced that with a three-level roundabout of 370 × 423 m.

### Pillars on roads (`OverlapExisting`), once the main cause

- The game puts a pillar at every node of a bridge. It also cuts every bridge piece longer than 80 m into equal parts and puts pillars there.
- **Where ramps join a street, the game moves the node by some 2 m.** A piece of 77 m between two such nodes can so get longer than 80 m, and then has a pillar in its middle. In recordings of 29 December 2026 no piece of up to 76 m had one. The solver counts with it since 0.2.1.
- `Posts.cs` predicts every pillar, and the solver moves its nodes so that none stands on a road. This took the refusals from 28 to 4, so the rule holds.
- Narrow roads stand on one post in the middle, wide ones on two. **Bridges with two lanes have two posts as well,** 2 m from the middle; the solver knows that only since 89eb3aa.
- The game wants 3 m from the middle of a post to the edge of a road.
- **Normal roads are narrower on a bridge,** because their sidewalks shrink to 3.5 m. With two lanes they stand on one post in the middle, with four on two at 6 m from the middle, with six or eight on two at 10 m. Read from the game's prefabs and `AlignSystem` on 2026-12-25, not seen in the game.

| Road | Lanes in each direction | Width on the ground | On a bridge |
|---|---|---|---|
| `Small Road` | 1 | 16 m | 14 m |
| `Medium Road` | 2 | 24 m | 20 m |
| `Large Road` | 3 | 32 m | 26 m |
| `XL Road Divided` | 4 | 40 m | 34 m |

- Only the node places decide where pillars go; the game gives no direct control.

- Between a highway and the C-D road beside it there are about 3 m for a post, and the solver looks for places every 5 m. `Collector.Finish` counts these steps from the middle, so that a place found once stays, wherever the ramps leave the C-D road.

### Folded surfaces (`InvalidShape`)

- It has one cause: the border of a road runs backwards somewhere. The game walks each half of a road, and the node pieces at its ends, in 8 steps.
- It happens at joints. The game cuts both roads of a joint back to where their facing borders meet. If a node, or a change from ground to bridge, comes before that, the surface folds.
- So the solver keeps both roads in one piece behind a joint (`Limits.Beside`) and keeps the whole joint either on the ground or on a bridge.
- The game cuts a road where it is 4 m above the ground. A joint near that height can fold, which is the likely cause of the refusals on hills. Since 89eb3aa joints on bridges start at least 5 m up, 5.5 m on uneven land. **Not proven, and not seen in the game.**
- A highway that is there already can't be lifted, so its joints were left out of that until 26 December 2026. A ramp that climbed too soon was then cut 8 to 50 m behind its joint. In the owner's recording of that day, a single point interchange on a curved highway is refused at such joints, with "Invalid shape" and "Overlapping items". Where a road crosses a highway, `Levels.Splits` now counts them and the plan scores worse for each, so the solver takes another where there is one. That this was the cause is **likely, not proven**: the sizes of the refused plans are not known.
- A piece also has to be longer than what its two joints cut off. The right and left turns of a single point interchange were as short as 25 m with 23 of them cut off, and six-lane roads cut off more than four-lane ones. Since 26 December 2026 `Corners.Tight` makes such plans score worse, and `Pieces.Halve` cuts a ramp of two pieces where the joints take the same part of both. **Not seen in the game yet.** The owner's recording shows right turns refused with "Invalid shape" where the road is met, which fits this. Worked out again with the sizes of the test run of 25 December 2026, the game took single points with four-lane roads where the joints take 98 to 101 % by the measure of `Corners.Taken`, which is stricter than the game. Six lanes gave up to 103 % and eight up to 106 % before, and now they stay below 96 %.
- Ramps at an avenue on the ground were all refused on 26 December 2026, about 10 m along the ramp: with a medium, a large and an XL divided road, while the same joints on a two-way highway were taken. A ramp began at the avenue's outer lane, so its outer edge lay 3.5 to 4.5 m inside the sidewalk's edge and came out from under it after 13 to 17 m. On a bridge, where the sidewalks are narrower, some were taken. Now a ramp of a street begins further out, with its outer edge at the edge of the sidewalk, as on highways (`Whole.Rim`). Seen on 26 December 2026, on flat land: a single point on a large road and a diamond on an XL divided road were taken and built. There the game moved the two nodes where the ramps join by 2.1 m (`NodeAlignSystem` puts a node in the middle of what meets there), so whoever looks for a planned node has to look a little farther (`RulesSystem.Find`).
- The same test refused every diamond and single point where a medium or a large road crossed the highway, at the middle of the last piece of that road, 24 m long, where it goes on as the old one. The dogbone on the same roads was taken; its last piece is 71 m. So the last piece of a street is now at least 60 m where there is room for it (`Pieces.Longer`). Seen on 26 December 2026, on flat land: a single point on a large road and a diamond on an XL divided road were taken and built. There the game moved the two nodes where the ramps join by 2.1 m (`NodeAlignSystem` puts a node in the middle of what meets there), so whoever looks for a planned node has to look a little farther (`RulesSystem.Find`).
- A highway may not change its lanes right behind an exit or right before an entry. On 27 December 2026 the game refused a plan with 25 m of three lanes between an exit and the extra lane of the next one. `Pieces.Slide` makes such a lane longer or shorter. **The new shape was not seen in the game yet.**
- One refused plan (turbine at 60 degrees) had folded joints 20 m up. Unexplained.
- Joints of 4 and 6 degrees were refused at first, and only a later plan of the solver passed. From 8 degrees on they pass.

### Other facts

- Clearance: about 8 m from surface to surface is refused, 9 to 10 m can pass. The solver uses 11 m.
- The game changes a road's construction where its height above the ground passes +2, +4, −2, −4 and −12 m. From about −12 m it is a tunnel.
- **Tunnels, read from the code of 1.7 and not seen in the game:** a piece is a tunnel when its start, middle and end all lie 8 m deep or more, and at least one of them 12 m (`NetCompositionHelpers.GetElevationFlags`). Nothing on the ground collides with it then. A shallower piece is an open cutting: only a bridge can pass over it. So the solver keeps a road under another one on the ground at least 12 m deep, 13 m as a rule, and lets pillars stand above such a tunnel. The game also cuts a road by itself where it passes 12 m, and counts the height at such a cut as 0 (`CourseSplitSystem`). So a piece that comes up out of the tunnel is a cutting up to its next node, and may not lie under a road on the ground. `Pieces.Tunnels` therefore puts a node into the tunnel on both sides of the road above.
- **Bridges, read from the same code:** a piece is a bridge when its start, middle or end lies 8 m up or more. A lower one counts as a road on the ground, and two such roads may not cross, however far one lies below the other (`OverlapExisting`). That happens on sloping land: a ramp 5.5 m up over one in a cutting of 5.5 m. The solver keeps 9 m there. **Not tried in the game yet.**
- The game would allow highway slopes up to 20 %. The solver's limits are about looks and driving.
- Ramps leave and join at 15 degrees. Earlier test builds used 12, and the player found many of those joints too narrow; since the change nearly all of these errors are gone. 25 degrees looks too sharp in pictures.

### Open ditches

Read from the code of 1.7 on 26 December 2026, **not seen in the game**.

- The game decides what a road becomes by its height above the land, which `CourseSplitSystem` measures and writes into `NetCourse` (`m_Elevation` of the piece and of both ends, 0 between -4 and 4 m). A road 4 to 12 m deep gets upright walls and leaves the land beside it as it is. A road with the height 0 counts as one on the ground, and the game moves the land to it, up or down, however far that is.
- So `DitchSystem` (`src/Mod/Digging.cs`) runs right after that, before the nodes are made. It sets the roads in the ditch to 0, and those that cross it to 8 m, which makes them bridges. `Ditch` (`src/Tool`) works out which is which, and needs no game for it.
- The game's own sides beside a road go over 8 m (`NetUtils.GetTerrainSmoothingWidth`), one value for all roads. For a ditch 11 m deep that is about 54 degrees.
- Gentler ones have to be dug into the land itself. `Digging` lowers the game's own height map (one place every 3.5 m) after the click, and lets `TerrainSystem.ApplyBrush` with an empty brush tell the rest of the game. As after the terrain tool, that land stays as it is when the roads are removed. Where a road or a building stands on the slope, the game keeps the land under it at its height.
- Bare rock: the shader that paints the land gets `_SplatRockLimit` = (500, 1500, 0.75, 0) and `_SplatGrassLimit` = (20, 300, 500, 0.5) from `TerrainMaterialSystem`. If the third number is a slope, rock begins at about 37 to 41 degrees. The shader itself is not readable, so **where it really begins has to be seen in the game**.
- In the preview: see "The land in the preview" below.

### Raised land

The same upside down, for `layers` 7 and 8, built on 26 December 2026, **not seen in the game**.

- A road that is told to lie 0 m above the land gets the land brought up to it. So `DitchSystem` sets the height of all roads of the plan to 0, and to 8 m where they pass over another road, also over one that was there before. A road in a tunnel, 12 m deep or more, doesn't count.
- `Digging` raises the height map after the click, for banks as gentle as "Land sides" says. Beside a lower road the land stays down (`Ditch.Bank`), and the bank there is as steep as the game's own, 1.4 m per metre. The land stays raised when the roads are removed.
- Where the banks would lie in water the plan is refused.
- In the preview: see the next section.

### The land in the preview

Read from the code of 1.7 on 26 December 2026, **not seen in the game**.

- `TerrainSystem` keeps the heights in one map (`heightmap`, saved with the city) and draws from it four pictures, coarse to fine around the camera, with the land flattened for roads and buildings (`m_HeightmapCascade`, `RenderCascades`, called by `TerrainRenderSystem`). The heights that the game counts with are read back from the second one.
- The land itself is drawn from what `TerrainSurface.CascadeTexture`, `_HeightMapArray` in its material and the global `colossal_TerrainTextureArray` say. `LandViewSystem` (`src/Mod/LandView.cs`) runs right after `TerrainRenderSystem`, in the same phase (`PreCulling`; in any other one the game leaves it out without a word, as the test of 26 December 2026 showed), copies the pictures that are new, draws the ditch or the raised land into the copy and sets those three to it. When the preview goes they are set back.
- The same is done for every preview with roads, not only with a ditch. `TerrainSystem` leaves out everything with `Temp`, both where it moves the land to a road and where it cuts the land out over one (`m_RoadsGroup`, `RenderClipAreas`). So the land covered each preview road that lies just below it, and only the blue outline and the lane lines were left. The owner reported that on 27 December 2026. `LandViewSystem` takes the borders of the preview's roads from the game (`EdgeGeometry` and the two node geometries), and `Relief` puts the land 0.4 m under them, with sides as steep as the game's own. Roads in tunnels stay covered. Land that lies lower than a road is not raised in the preview. **Checked outside the game only.**
- That takes about 1 ms on the build server, 3 ms for a made-up interchange 2 km across with its middle on bridges, and 5 to 7 ms if all of its roads lie on the ground (measured with Mono, the shape alone). After one of more than 4 ms the next is made on another thread and comes a frame later. Otherwise it happens at once, in the frame in which the shape of the roads changes, so the land goes along with them. When one of these took more than 4 ms during a drag, the log says so after it ("Land: ... new shapes while dragging").
- So the city never changes for a preview: nothing has to be put back before saving, and plans, water and undo go by the real heights.
- `Relief` (`src/Tool`) works the shape of a ditch out on other threads, in about 0.02 to 0.2 seconds for the largest types on the build server. While something is dragged the land can be that much behind the roads. Until the first shape is there the tool paints the edges as before, also when this fails.
- What it doesn't show: rock on steep sides (the paint of the land goes by the real heights), and trees beside the road stay at their height until it is built.
- The copy takes about 128 MB of graphics memory, only while the tool is active. Since every preview with roads that the land would cover needs it, it is there most of the time then. For a new shape only the part where the last one was is copied again.

### Ramps at a two-way highway

Read from the game's code (`LaneSystem`, `NetUtils.IsTurn`), not seen in the game.

- A ramp that comes in at 15 degrees is almost a U-turn for the other direction, and the game counts it as a left turn, or a right turn where traffic keeps left. The game offers such turns, so the plan forbids that side for the highway and for the ramp (`Rules.Against`, `Rules.Forbid`).
- From 139 degrees on a turn counts as turning round. A loop that meets a road at 40 degrees asks one direction for a turn of 140. Without a lane of its own for it the game marks that way as unsafe, and `Rules.Tidy` took it away beside other traffic. Since 26 December 2026 it stays when no other lane leads there, and counts as a usual way.
- The ramps end on the outer lane, so for traffic on its own side the way on and off is no turn.

### Where two one-way roads become a two-way highway

Read from the game's own interchanges (version 1.7, `resources.assets`) on 25 December 2026. **What the solver makes of it has not been seen in the game.**

- `Highway Twoway - 2 lanes` is 12 m wide, with its lanes 2 m from the middle. With 4 lanes it is 20 m wide, and the middle of each direction is 4 m from its own middle. There is no median.
- In ready-made interchanges both one-way roads end at one node with the two-way one. Their curves end beside the node, exactly on their lanes, with 11 to 22 degrees on each side and first pieces 29 to 37 m long.
- The solver does the same with up to 7.5 degrees on each side, together the angle of a ramp's joint, and first pieces of 60 m (`Narrow` in `Stumps.cs`).
- `City` reads the lanes from the road as it is built (`NetCompositionLane`), so that roads with more lanes one way and cities with traffic on the left should come out right too.

### Where an avenue parts into two one-way roads

Read from the files and the code of version 1.7 on 25 December 2026, **not seen in the game**.

- The lanes of one direction, in metres from the middle of the road: Small Road 1.5; Medium Road 1.5 and 4.5; Large Road 1.5, 4.5 and 7.5; XL Road Divided 2.5, 5.5, 8.5 and 11.5.
- The game puts traffic lights on such a node by itself: Medium, Large and XL Road prefer them, and two ways arrive (`CompositionSelectSystem.GetNodeFlags`). `General.RemoveTrafficLights` in the node's `Upgraded` stops that. Small Road and highways don't prefer lights.
- A crosswalk across the avenue's end is likely, because three roads meet and the avenue has sidewalks. `Side.RemoveCrosswalk` on that piece should take it away; the mod doesn't do it yet.
- `City` counts a bus lane, or a lane shared with trams, as a car lane.

### Crosswalks

Read from the code of version 1.7 on 28 December 2026. The owner saw crosswalks all over a diverging diamond that day; the build without them has **not been seen in the game**.

- Wherever three or more roads meet, each road with sidewalks on both sides gets a crosswalk, with or without traffic lights (`CompositionSelectSystem.GetNodeFlags`). A ramp gets sidewalks at the node from its neighbours, and with them a crosswalk.
- Each crosswalk can be taken away on its own: `Side.RemoveCrosswalk` in the `Upgraded` of the road, on the right for its end and on the left for its start, as with forbidden turns. The game's own road tool does the same.
- Without the crosswalk people can still cross there. The lane for them stays, marked `Unsafe`: nothing is painted, there is no signal, they run, and finding a way avoids it (`LaneSystem.CreateNodePedestrianLane`, `PathUtils`). So no sidewalk is cut off. Traffic (its public source of that day) makes these lanes the same way, and Traffic Manager gives them no phase.
- **A trap:** where one road comes in and two lead away, a crosswalk is the only reason for traffic lights, and it counts for each road alone. If one road there has none, the game drops `RemoveTrafficLights` from the node, and the next change nearby lights it for the crosswalk that is left. So there all go or none.
- `src/Tool/Crosswalks.cs` chooses them, for the diverging diamond only. The four over the ramps that come from the highway stay. At the four ramps that lead away all go, because of the trap.
- A path that ends in a node of a road makes a crosswalk there too, and counts as a reason for lights.

### Traffic lights and turn bans

New since the SPUI, and **not seen in the game yet**.

- The solver names the junctions (`Pieces.lights`) and the turns (`Bit.banTo`, `Bit.banFrom`). Setting them is the mod's part.
- **Lights** are a road service of the game that is placed on a node after the roads stand. Subcontractor does that in the same undo step (`Lights()` in `SolveInterchange.cs`, `RoadServices.cs`). A city has them only once they are unlocked.
- **Turn bans** are flags of the road's composition and go in with the road itself (`Bans()` in `SolveInterchange.cs`). Which side of the road they belong to depends on the end of the road, and is swapped where traffic keeps left. That swap is read from the code, not tried.
- For the player's tool more turns are forbidden, and the Traffic and Traffic Manager mods are used when they are there: [movements.md](movements.md). Plans for other mods don't have these rules yet.
- They only work at real intersections. At merges and roundabouts the game ignores them.
- The game gives both directions of the road one shared green only when they line up within about 2.5 degrees. The solver keeps the road straight there.

## Known faults and gaps

**In this copy, but never seen in the game:**

- the SPUI, with its lights and turn bans;
- the smaller turbines, cloverstacks and stacks that the new search finds;
- pillars on the Pinavia ring, two posts under two-lane bridges, and the higher joints on hills;
- highways that stay on the ground under a service interchange. Slanted diamonds became longer by that: in one comparison 510 instead of 396 m at 60 degrees;
- tunnels and roads in another order (`layers`). Seen in the owner's recording of 26 December 2026: a road in a tunnel under a highway on the ground is taken, at a single point interchange. Some of its layouts were refused at the ramps in the tunnel, with "Invalid shape" and "Overlapping items"; the cause is not known. Still to look at: how the mouths look where ramps leave, whether joints in the cutting or in the tunnel are taken, and tunnels under water, which nothing checks.

**Look at these first** when the game sees this copy: a SPUI at 70, 80, 100 and 110 degrees with the usual gap of 24 m, because its middle pillars come within 2 to 3 m of the highway. A wider gap or `road_over` 0 avoids that. `BenchSpui.cs` asks the game more: whether it takes two arms of a road and four ramps in one node, what lights and pillars do there, and how low a road may cross (8.6, 9, 10 and 11 m). **No test checks yet whether the turn bans stay.**

**Seen in the game, still open:**

- Built highways are steeper than the 4 % that was asked for: up to 5.4 % on a cloverstack, 6.5 % on one at 75 degrees, 6 % on a Pinavia, even on level ground.
- Some built highway bends are tight: 104 m on a Pinavia, with a kink of 15 degrees, and 162 m on a cloverstack at 75 degrees. The kink may only be the test taking the branch of a joint for one; that was changed in the test since.
- On the test hill a Pinavia lacked 80 m to come down.

**Lanes that lead nowhere, from the test in the game of 26 December 2026 and the game's code:**

- Where two roads go on in one line the game has no lanes in the node. It joins the roads' own lanes there, and only at nodes marked `Updated` (`LaneReferencesSystem`, `FixSkippedLanesJob`). So whoever marks a road has to mark **both its end nodes** too. `RulesSystem` marked only the junction and its roads, and at the other ends of those roads the way was cut. That is changed, and not seen in the game yet.
- The game sees a turn from where two lanes lie, not only from their directions (`NetUtils.IsTurn`): 10 m to the side within a junction is a left or right turn, although both roads go the same way. In the middle of a single point the plan forbade left and right turns for all four arms, so each left turn there was shut, and `Connect` passed over the shut lanes. `Rules.Aside` now looks at the place too, and `Connect` opens a way that is meant and has only shut lanes. Seen in the game on 26 December 2026 with the Traffic mod. Without that mod one of the two ramps stayed shut the same day: the solver's own plan (`Plan.bans`) still forbade right turns for the ramps in the middle, and the way to the road is 15 m to the right. For a turn round, parallel to the ramp, the game's side hangs on rounding, so only one of two equal ramps was shut. The ramps have no such ban any more. Seen on 27 December 2026: one was still shut on empty land and both on an avenue, because `Rules.Forbid` forbade left turns for them, meant for turning round. The ramp ends beside the road's own end, so the game can take the way on for a turn round to either side. Now these ramps have no ban at all. Without the Traffic mod drivers can then turn round there or go straight on to the other ramp; not seen in the game yet.
- The game takes out a node where the same road goes on straight, or moves it (`NodeReductionSystem`). So an interchange on a highway that was there has fewer nodes than its plan.

**Found outside the game:**

- Hills of 130 m have no solution for nearly every type, and some types fail at 70 m.
- A turbine whose left turns bend with 110 m (then `sweep_radius` 110) had four pillars only 2.2 to 2.5 m from a road.

**Only tested outside the game:** railways passing through, staying inside an area, and traffic on the left.
