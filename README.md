# Instachange

Parametric interchange builder for Cities: Skylines II.

**State:** this repository holds the interchange solver and its tests. There is no mod yet: no game code, no tool, no UI. This is the solver's only home: the mod [Subcontractor](https://github.com/HydrateFrequently/Subcontractor) will need Instachange from its version 0.5.0 on.

The solver works out an interchange for one particular place. It bends one of 22 types to the angle, the curves and the land there, and answers with finished roads. It is plain C# without any game types.

| Where | What |
|---|---|
| `src/Solver/` | the solver |
| `tests/` | its test, and `Example.cs`, the shortest way from a question to roads |
| `reference/` | code from Subcontractor that built the solver's roads in the game, only to read |
| [docs/handover.md](docs/handover.md) | **start here:** what is done, what is left, and what the player tool should be |
| [docs/solver.md](docs/solver.md) | how to use the solver: inputs, outputs, settings, tests |
| [docs/game.md](docs/game.md) | what the game accepts and refuses, and how to preview, build and undo |
| [docs/interface.md](docs/interface.md) | **the first thing to build:** what Subcontractor calls, and how one mod depends on another |

```
tests/example.sh     # one question answered, with timings
tests/run.sh 0/18    # one eighteenth of the test
```

Both need only [mono](https://www.mono-project.com/) (`mcs` and `mono`), not the game.

Licence: GPL-3.0, see [LICENSE](LICENSE).
