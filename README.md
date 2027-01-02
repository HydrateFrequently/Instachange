# Parametric Interchanges

![Ways to shape an interchange](Properties/Screenshots/info-1-shape-it.png)

**Interchanges for Cities: Skylines II, made easy and elegant.** Choose one of 30 types and point at a location. The mod calculates the ramps, bridges and heights for that very spot. Then drag the roads into shape on the map and press **Build**.

- **[Get the mod](https://mods.paradoxplaza.com/mods/174177/Windows)** on Paradox Mods
- **[Read the user guide](docs/user-guide.pdf)**: pages 1 to 5 contain a quick guide, followed by the full guide
- **[See the changes](CHANGELOG.md)** in version 0.2.2
- **[Report a problem](https://github.com/HydrateFrequently/Parametric-Interchanges/issues)**

![The 30 types](Properties/Screenshots/info-7-30-types.png)

## For developers

The mod was formerly called Instachange. The assembly, the namespace and the log retain the old name, so that other mods and saved settings continue to find them.

Other mods can request interchanges from it, as described in [docs/interface.md](docs/interface.md). [Subcontractor](https://github.com/HydrateFrequently/Subcontractor) has relied on it since version 0.5.0.

The solver adapts a type to the angle, the curves and the terrain of one particular location, and returns finished roads. It is written in plain C# and uses no types from the game.

| Location | Contents |
|---|---|
| `src/Solver/` | the solver |
| `src/Api/` | the interface for other mods, from a question to finished roads. It uses no game types either |
| `src/Tool/` | the decisions of the player's tool: tiles and texts, settings, aiming and searching. It uses no game types |
| `src/Mod/` | the part that communicates with the game: loading, reading the city, the tab in the road menu, and the tool with its preview |
| `src/UI/` | the panels and icons, as the game loads them. They require no build step |
| `tests/` | the test of the solver, `Api/` for the interface, and `Example.cs`, the shortest route from a question to roads |
| `reference/` | code from Subcontractor that built the solver's roads in the game, for reference only |
| [docs/handover.md](docs/handover.md) | **start here:** the completed work, the remaining work, and the aims of the player's tool |
| [docs/solver.md](docs/solver.md) | the use of the solver: inputs, outputs, settings and tests |
| [docs/game.md](docs/game.md) | what the game accepts and rejects, and how to preview, build and undo |
| [docs/movements.md](docs/movements.md) | the permitted movements at each junction of each type, and the code that sets them |
| [docs/interface.md](docs/interface.md) | the functions that other mods call, and how one mod depends on another |
| [docs/testing.md](docs/testing.md) | the tests outside the game, and the one that runs within it |
| [docs/painting.md](docs/painting.md) | the road paint, an experiment that is off by default |
| [docs/words.md](docs/words.md) | the name of each part and setting, and the reasons for it |

```
tests/example.sh     # one question answered, with timings
tests/run.sh 0/18    # one eighteenth of the test
tests/api.sh         # the interface and the player's tool, with a made-up city
dotnet build -c Release -p:ManagedPath="<the game>/Cities2_Data/Managed"   # the mod, to bin/mod/
```

The first two require only [mono](https://www.mono-project.com/) (`mcs` and `mono`), and the others require the .NET SDK 8. Only the mod itself requires the game.

## Licence

GPL-3.0, see [LICENSE](LICENSE). This is a fan project. It is neither made nor endorsed by Colossal Order or Paradox Interactive.
