#!/usr/bin/env bash
# Pulls at points outside the game, several at once, to compare how much moves. OLD: a folder with an earlier version, with its own tests/trial (there Sim.cs can only use what that version has). DOTNET: the dotnet to use. JOBS: how many at once.
# OUT: where the results go. LANDS, WAYS, TYPES: what to run.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; dotnet="${DOTNET:-dotnet}"; out="${OUT:-$here/out}"; mkdir -p "$out"
[ -n "${BUILT:-}" ] || for d in "$here" ${OLD:+"$OLD/tests/trial"}; do (cd "$d"; "$dotnet" build -c Release -v quiet -nologo ${NET:+-p:NET=$NET} Sim.csproj | grep -E "error" || true); done
one() { # way rough seed type
  local at="$here"; export OLD_WAY= STOP=; case $1 in before) at="$OLD/tests/trial"; export OLD_WAY=1;; all) export STOP=all;; nowait) export WAIT=0;; esac
  OLD=$OLD_WAY timeout 240 "$dotnet" "$at/bin/Sim.dll" all onlydrag r=$2 s=$3 l=3 "t=$4" sec=2 from=grab oneway ${MORE:-} > "$out/$1_$2_$3_${4// /_}.txt" 2>&1 || echo "failed: $*"
}
export -f one; export here dotnet out OLD PACE="${PACE:-66}"
types="${TYPES:-Stack|Cloverstack|Three flyovers and a loop|Turbine|Cloverleaf|Cloverleaf with C-D roads}"
for land in ${LANDS:-0/1 14/1 14/2 14/3 14/4 30/1 30/2 30/3}; do for way in ${WAYS:-before now}; do while IFS= read -r -d '|' t; do printf '%s\0%s\0%s\0%s\0' "$way" "${land%/*}" "${land#*/}" "$t"; done <<< "$types|"; done; done | xargs -0 -n 4 -P "${JOBS:-4}" bash -c 'one "$@"' _
echo DONE
