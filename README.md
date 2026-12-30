# Parametric Interchanges

![Ways to shape an interchange](Properties/Screenshots/info-1-shape-it.png)

**Interchanges for Cities: Skylines II, made easy and elegant.** Pick one of 25 types and point at a place. The mod works out the ramps, bridges and heights for that spot. Then pull the roads into shape on the map and press **Build**.

- **[Get the mod](https://mods.paradoxplaza.com/mods/174177/Windows)** on Paradox Mods
- **[Read the guide](docs/user-guide.pdf)**: a quick guide on pages 1 to 5, then the full one
- **[What is new](CHANGELOG.md)** in 0.2.1
- **[Report a problem](https://github.com/HydrateFrequently/Parametric-Interchanges/issues)**

![The 25 types](Properties/Screenshots/info-7-25-types.png)

## For developers

The mod was called Instachange before. The assembly, the namespace and the log keep that name, so that other mods and saved settings still find them.

Other mods can ask it for interchanges, see [docs/interface.md](docs/interface.md). [Subcontractor](https://github.com/HydrateFrequently/Subcontractor) needs it from its version 0.5.0 on.

The solver bends a type to the angle, the curves and the land of one place, and answers with finished roads. It is plain C# without any game types.

| Where | What |
|---|---|
| `src/Solver/` | the solver |
| `src/Api/` | what other mods call: from a question to finished roads. No game types either |
| `src/Tool/` | what the player's tool decides: tiles and texts, settings, aiming, searching. No game types |
| `src/Mod/` | the part that knows the game: loading, reading the city, the road menu's tab, the tool with its preview |
| `src/UI/` | the panels and icons, as the game loads them. No build step |
| `tests/` | the solver's test, `Api/` for the interface, and `Example.cs`, the shortest way from a question to roads |
| `reference/` | code from Subcontractor that built the solver's roads in the game, only to read |
| [docs/handover.md](docs/handover.md) | **start here:** what is done, what is left, and what the player tool should be |
| [docs/solver.md](docs/solver.md) | how to use the solver: inputs, outputs, settings, tests |
| [docs/game.md](docs/game.md) | what the game accepts and refuses, and how to preview, build and undo |
| [docs/movements.md](docs/movements.md) | who may go where at each junction of each type, and what sets it |
| [docs/interface.md](docs/interface.md) | what other mods call, and how one mod depends on another |
| [docs/testing.md](docs/testing.md) | the tests outside the game, and the one that runs in it |
| [docs/painting.md](docs/painting.md) | the road paint, an experiment that is off by default |
| [docs/words.md](docs/words.md) | what each part and setting is called, and why |

```
tests/example.sh     # one question answered, with timings
tests/run.sh 0/18    # one eighteenth of the test
tests/api.sh         # the interface and the player's tool, with a made-up city
dotnet build -c Release -p:ManagedPath="<the game>/Cities2_Data/Managed"   # the mod, to bin/mod/
```

The first two need only [mono](https://www.mono-project.com/) (`mcs` and `mono`), the others the .NET SDK 8. Only the mod itself needs the game.

## Licence

GPL-3.0, see [LICENSE](LICENSE). This is a fan project. It is not made or endorsed by Colossal Order or Paradox Interactive.
