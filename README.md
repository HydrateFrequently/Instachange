# Instachange

Parametric interchange builder for Cities: Skylines II.

**State:** this repository holds the interchange solver and its tests. There is no mod yet: no game code, no tool, no UI.

The solver works out an interchange for one particular place. It bends one of 22 types to the angle, the curves and the land there, and answers with finished roads. It is plain C# without any game types.

| Where | What |
|---|---|
| `src/Solver/` | the solver |
| `tests/` | its test, and `Example.cs`, the shortest way from a question to roads |
| `tools/update-solver.sh` | brings later solver changes over from Subcontractor |
| [docs/handover.md](docs/handover.md) | **start here:** what is done, what is left, and what the player tool should be |
| [docs/solver.md](docs/solver.md) | how to use the solver: inputs, outputs, settings, tests |
| [docs/game.md](docs/game.md) | what the game accepts and refuses, and how to preview, build and undo |

```
tests/example.sh     # one question answered, with timings
tests/run.sh 0/18    # one eighteenth of the test
```

Both need only [mono](https://www.mono-project.com/) (`mcs` and `mono`), not the game.

Licence: GPL-3.0, see [LICENSE](LICENSE).
