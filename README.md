# Parametric Interchanges

Parametric interchange builder for Cities: Skylines II, formerly called Instachange. The assembly, the namespace and the log keep the old name, so that other mods and saved settings still find them.

**State:** version 0.2.1 is on [Paradox Mods](https://mods.paradoxplaza.com/mods/174177/Windows). Players get a tab in the road menu. Other mods can ask it for interchanges: [Subcontractor](https://github.com/HydrateFrequently/Subcontractor) needs it from its version 0.5.0 on. What is new: [CHANGELOG.md](CHANGELOG.md).

The solver works out an interchange for one particular place. It bends one of 25 types to the angle, the curves and the land there, and answers with finished roads. It is plain C# without any game types.

| Where | What |
|---|---|
| `src/Solver/` | the solver |
| `src/Api/` | what other mods call: from a question to finished roads. No game types either |
| `src/Tool/` | what the player's tool decides: tiles and texts, settings, aiming, searching. No game types |
| `src/Mod/` | the part that knows the game: loading, reading the city, the road menu's tab, the tool with its preview |
| `src/UI/` | the panels and icons, as the game loads them. No build step |
| `tests/` | the solver's test, `Api/` for the interface, and `Example.cs`, the shortest way from a question to roads |
| `reference/` | code from Subcontractor that built the solver's roads in the game, only to read |
| [docs/user-guide.pdf](docs/user-guide.pdf) | **for players:** how to use the mod. A quick guide on pages 1 to 5, then the full guide |
| [docs/handover.md](docs/handover.md) | **start here:** what is done, what is left, and what the player tool should be |
| [docs/controls.md](docs/controls.md) | how players control everything: gestures, colours, where settings live. **Read before adding any control** |
| [docs/solver.md](docs/solver.md) | how to use the solver: inputs, outputs, settings, tests |
| [docs/game.md](docs/game.md) | what the game accepts and refuses, and how to preview, build and undo |
| [docs/movements.md](docs/movements.md) | who may go where at each junction of each type, and what sets it |
| [docs/interface.md](docs/interface.md) | what other mods call, and how one mod depends on another |
| [docs/words.md](docs/words.md) | what each part and setting is called, and why |

```
tests/example.sh     # one question answered, with timings
tests/run.sh 0/18    # one eighteenth of the test
tests/api.sh         # the interface and the player's tool, with a made-up city
dotnet build -c Release -p:ManagedPath="<the game>/Cities2_Data/Managed"   # the mod, to bin/mod/
```

The first two need only [mono](https://www.mono-project.com/) (`mcs` and `mono`), the others the .NET SDK 8. Only the mod itself needs the game.

Licence: GPL-3.0, see [LICENSE](LICENSE).
