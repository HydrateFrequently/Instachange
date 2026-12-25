# The game side

What a mod has to do around the solver, and what is known about the game. It comes from [Subcontractor](https://github.com/HydrateFrequently/Subcontractor), a mod that already builds the solver's plans in the game. File names below are in its `src/` on the branch `wip-0.5.0`. That code is mixed with Subcontractor's own needs (an AI agent, permissions, logs), so it is not copied here. Read it as an example.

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

## What the game refuses

The last test run in the game had 389 interchanges, on the build before this copy:

| Result | Number |
|---|---|
| Accepted (31 really built, 323 as a preview) | 354 |
| Refused by the game | 28 |
| No solution from the solver | 7 |

Accepted by kind of test: 68 of 80 at other angles, 36 of 40 on curved highways, 168 of 182 with a size at its least or most, 15 of 20 on hills.

### Pillars on roads (`OverlapExisting`), the main cause

- The game puts a pillar at every node of a bridge. It also cuts every bridge piece longer than 80 m into equal parts and puts pillars there.
- The solver used to make pieces of 81 to 140 m over roads, and the game then put a pillar in the middle of the road below. This copy avoids that. `Posts.cs` predicts every pillar, and found 523 of the 566 pillar errors of that run at the right place.
- **This fix has not been seen in the game yet.** Outside the game nearly all the flat test cases are clean by that rule.
- Narrow roads stand on one post in the middle, wide ones on two. Only the node places decide where pillars go; the game gives no direct control.

### Folded surfaces (`InvalidShape`)

- It has one cause: the border of a road runs backwards somewhere. The game walks each half of a road, and the node pieces at its ends, in 8 steps.
- It happens at joints. The game cuts both roads of a joint back to where their facing borders meet. If a node, or a change from ground to bridge, comes before that, the surface folds.
- So the solver keeps both roads in one piece behind a joint (`Limits.Beside`) and keeps the whole joint either on the ground or on a bridge.
- A few refusals are still unexplained.

### Other facts

- Clearance: about 8 m from surface to surface is refused, 9 to 10 m can pass. The solver uses 11 m.
- The game changes a road's construction where its height above the ground passes +2, +4, −2, −4 and −12 m. From about −12 m it is a tunnel.
- The game would allow highway slopes up to 20 %. The solver's limits are about looks and driving.
- Ramps leave and join at 15 degrees. Earlier test builds used 12, and the player found many of those joints too narrow; since the change nearly all of these errors are gone. 25 degrees looks too sharp in pictures.

## Known faults and gaps

- Some joints are still refused as `InvalidShape`.
- On hills about a quarter of the cases failed.
- The built three-level roundabout had a bend of 34 m where 95 m was planned.
- Built cloverstacks and stacks had highway slopes of about 6.5 % and bends tighter than planned, even on level ground.
- In this copy, but never seen in the game: the pillar fix, the Pinavia ring without gaps, one shared lane between the loops of a cloverleaf, and highway-type rings for roundabouts between two highways.
- Only tested outside the game: railways passing through, staying inside an area, traffic on the left, and the free choice of type.
