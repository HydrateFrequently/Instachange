# Instachange

Parametric interchange builder for Cities: Skylines II.

**State:** the interchange solver, and a first mod around it that answers other mods. **The mod has not run in the game yet**, and there is no tool for players and no UI. The mod [Subcontractor](https://github.com/HydrateFrequently/Subcontractor) will need Instachange from its version 0.5.0 on.

The solver works out an interchange for one particular place. It bends one of 21 types to the angle, the curves and the land there, and answers with finished roads. It is plain C# without any game types.

| Where | What |
|---|---|
| `src/Solver/` | the solver |
| `src/Api/` | what other mods call: from a question to finished roads. No game types either |
| `src/Mod/` | the part that knows the game: loading, and reading the city |
| `tests/` | the solver's test, `Api/` for the interface, and `Example.cs`, the shortest way from a question to roads |
| `reference/` | code from Subcontractor that built the solver's roads in the game, only to read |
| [docs/handover.md](docs/handover.md) | **start here:** what is done, what is left, and what the player tool should be |
| [docs/solver.md](docs/solver.md) | how to use the solver: inputs, outputs, settings, tests |
| [docs/game.md](docs/game.md) | what the game accepts and refuses, and how to preview, build and undo |
| [docs/interface.md](docs/interface.md) | what other mods call, and how one mod depends on another |

```
tests/example.sh     # one question answered, with timings
tests/run.sh 0/18    # one eighteenth of the test
tests/api.sh         # the interface, with a made-up city
dotnet build -c Release -p:ManagedPath="<the game>/Cities2_Data/Managed"   # the mod, to bin/mod/Instachange.dll
```

The first two need only [mono](https://www.mono-project.com/) (`mcs` and `mono`), the others the .NET SDK 8. Only the mod itself needs the game.

Licence: GPL-3.0, see [LICENSE](LICENSE).
