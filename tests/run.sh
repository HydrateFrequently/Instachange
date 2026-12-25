#!/usr/bin/env bash
# Builds the solver with its test and runs it, outside the game. Needs only mono (mcs). Arguments go to the test, see docs/solver.md.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"; out="$here/bin"; mkdir -p "$out"
mcs -langversion:latest -nowarn:0649 -out:"$out/solver.exe" "$here"/tests/{SolverTest,BenchCases}.cs "$here"/src/Solver/*.cs
exec mono "$out/solver.exe" "$@"
