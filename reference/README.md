# Code from Subcontractor, to read

These files show how the mod Subcontractor built the solver's plans in the game. **They are not part of Instachange and don't compile on their own.** They are here because Subcontractor 0.5.0 drops the solver, and with it part of this code.

Commits named in the documents, such as `2d8be0f`, `525e851` and `89eb3aa`, are also Subcontractor's.

The files are unchanged copies from [Subcontractor](https://github.com/HydrateFrequently/Subcontractor) at commit `be8f2c984f3bee9ada394b27a07278137ee2efc741ff9eee85688d73ec4a889e`. That commit is also its branch `solver-final`, where all other files can be looked up. Don't look on `wip-0.5.0` or `main`.

| File in `src/` | What it is good for |
|---|---|
| **`SolveInterchange.cs`** | **Start here.** From a question to a built interchange: reads the place, solves, makes roads, previews, builds, sets lights |
| `Courses.cs` | roads as the game's definitions (`Emit`); `RoadKind`, `Mainline`, and roads nearby (`Site`) |
| `GameLimits.cs`, `GameRules.cs` | numbers of a road type: pillars, longest bridge piece, slopes |
| `Highway.cs`, `MadeRoads.cs` | of these only `Highway.Wider` (a type with more lanes) and `MadeRoads.One` (an unlocked road type) |
| `World.cs`, `Clear.cs`, `Layout.cs`, `Fmt.cs`, `Partway.cs`, `Shapes.cs` | helpers: the city, ground and water, curves, ids as text. Of the last two only `Partway.kLane` and `Shapes.Name` |
| `MainThread.cs`, `Work.cs` | work on the game's main thread, asked for from another one |
| `AgentToolSystem.cs`, `Turns.cs` | the tool that previews and applies, and how it borrows the game's tool slot |
| `Undo.cs`, `Restore.cs`, `Heirs.cs`, `Older.cs` | undo, and which roads were there before |
| `RoadServices.cs` | traffic lights and other upgrades on roads that stand |
| `Faults.cs` | the game's errors as text, with place and what is in the way |
| `Bench*.cs` | the test in the game. `BenchSolver.cs` runs the interchanges one after the other, `BenchSpui.cs` the tests for the SPUI. Most of the cases are in [`tests/BenchCases.cs`](../tests/BenchCases.cs) |
| `OtherMods.cs`, `ModShape.cs` | how Subcontractor finds other mods while the game runs |
| `Mod.cs` | where each system is registered |

`CityMcp.csproj` shows which of the game's DLLs a mod like this needs, and that they are not copied along (`Private` false).

**Names that mean two things:** `Site` and `Highway` are classes in `CityMcp` (the city) and in `RampSolver` (the solver). `Ends` is a method in `SolveInterchange.cs` and also a file of the solver.

The code is mixed with what an AI agent needs: jobs, permissions, plans, logs. Leave that out.
