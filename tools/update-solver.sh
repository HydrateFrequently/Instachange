#!/usr/bin/env bash
# Brings later changes of the solver over from Subcontractor, on top of what was changed here. Usage: tools/update-solver.sh [branch]
# It leaves the result staged, with conflict marks where both sides changed the same lines. It commits nothing.
set -euo pipefail
cd "$(dirname "$0")/.."; from=https://github.com/HydrateFrequently/Subcontractor.git; mark=src/Solver/COPIED_FROM; old="$(cat $mark)"
[ -z "$(git status --porcelain --untracked-files=no)" ] || { echo "Commit or stash your changes first."; exit 1; }
git fetch --no-tags "$from" "${1:-wip-0.5.0}"; new="$(git rev-parse FETCH_HEAD)"
git cat-file -e "$old^{commit}" 2>/dev/null || git fetch --no-tags "$from" "$old" || { echo "Subcontractor no longer has $old, so there is nothing to compare with. Compare the files by hand."; exit 1; }
patch="$(mktemp)"; trap 'rm -f "$patch"' EXIT
# The list of cases lives in src/ there and in tests/ here.
git diff --full-index --binary "$old" "$new" -- src/Solver tests/SolverTest.cs src/BenchCases.cs | sed 's#\([ab]\)/src/BenchCases\.cs#\1/tests/BenchCases.cs#g' > "$patch"
[ -s "$patch" ] || { echo "The solver has not changed since $old."; exit 0; }
ok=0; git apply --3way --index "$patch" || ok=1
echo "$new" > $mark; git add $mark; git status --short
[ $ok = 0 ] && echo "Done. Run tests/run.sh, then commit." || { echo "Solve the conflicts, run tests/run.sh, then commit."; exit 1; }
