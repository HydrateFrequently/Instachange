# Handover: from solver to player tool

Written on 25 December 2026 for whoever builds the mod in this repository. "The owner" is the owner of this repository. Their wishes below were given while the solver was made.

## The goal

The owner wants the solver to become something **a human can use, with a sleek UI that integrates seamlessly into the Cities: Skylines II experience**: a tool for building interchanges while building a city.

## What is here

- The solver and its tests, copied from [Subcontractor](https://github.com/HydrateFrequently/Subcontractor) (an AI agent mod for the same game). `src/Solver/COPIED_FROM` holds the commit; the branch is `wip-0.5.0`.
- No game code, no project file, no UI.

Read next: [solver.md](solver.md) for how to call it, [game.md](game.md) for what the game does with the result. A longer design document with drawings is at https://claude.ai/artifact/TkCtk6QuQdT6JtfZyrnHno (private to the owner).

## How far it is

| | State |
|---|---|
| Solver outside the game | All tests pass on this copy |
| Seen in the game | An earlier build: 354 of 389 interchanges accepted, 31 of them really built |
| Newest fixes, mostly for pillars | In this copy, **not seen in the game yet** |
| A tool for players | Nothing exists |

Known faults are at the end of [game.md](game.md). Missing in the solver:

- Single point and diverging diamond can only be drawn. Windmill, hybrid, braided and double trumpet are not made.
- Two parallel ramps can't share one two-way road, a trick the owner likes.
- All loops of an interchange share one radius, and so do all flyovers.
- It looks at random and finds a good answer, not the best. The same turbine came out between 560 and 1,457 m wide depending on `seed`.
- No tunnels. It doesn't see buildings.
- An existing highway must be free of other junctions on the stretch that is replaced. An existing highway that ends here can only be joined at its open end.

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

Suggested by Claude, not decided by the owner:

- Turning the interchange by hand with the mouse.
- Pointing at a highway or a crossing, and the tool reads the angle, lanes and gap from what is there.
- The next best type or variant at one key, because the search is random and tastes differ.
- Sliders made from `recipe.knobs`. A value the player sets is fixed; the rest stays free.
- The solver's reason in plain words when nothing fits, at the place it names.
- The price, and a warning about buildings that would go, before the click.

The main difficulty is speed. Simple types answer in tens of milliseconds, but a stack or turbine takes about half a second for one try and many seconds for a good search. A way to handle that:

1. While the mouse moves, solve only the chosen type, with few tries and small ranges around the last sizes. Drop a solve that is out of date through `stop`; it is only asked between tries.
2. Show the last plan that fitted until the next one is ready.
3. When the mouse rests, search longer and let the preview improve (`seen`).
4. Check with the game's own preview, which is the final word, before the click builds.

## A possible order of work

1. A project file for a mod that compiles `src/Solver/**` and loads in the game.
2. The part between solver and game, with one fixed case: a diamond on flat land. See the list at the top of [game.md](game.md).
3. The tool: point, preview, build, undo.
4. Existing highways, then hills, left-hand traffic and railways.
5. The panel with types and settings.

Open questions for the owner: which junction comes first (new highways, or an existing crossing), whether a player can choose the road types, and whether the mod needs its own undo.

## Keeping up with Subcontractor

The solver still changes there. `tools/update-solver.sh` fetches the newest version and applies only what changed since `COPIED_FROM`, on top of changes made here. It stages the result and commits nothing. Run the tests before committing.

Fixes made here don't flow back by themselves. To keep both easy to update, keep game code out of `src/Solver/` and leave the file names as they are.
