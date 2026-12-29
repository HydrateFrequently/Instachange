#!/usr/bin/env bash
# The tests that run by default outside the game. docs/testing.md says what each group has found, and what was left out for that reason.
#   tests/short.sh <results>                                     for each change: interface, stage checks, road ends and big pulls
#   tests/short.sh <results> <commit before> <recordings folder>  before publishing: all that, big fast sessions, the solver, and the recorded pulls against the build before
# N=16 is how many run at once (12 while somebody plays, so that 4 cores stay free). Lowest priority. Needs the .NET SDK 8 and python3; the solver test needs mono, and is left out without it.
# What needs the computer for itself runs after the rest, a few at a time. What fails runs once more by itself: red twice is WRONG, red only in between others is BUSY. BUSY is no pass: a player's computer can be slow too.
# The results hold somebody's land when recordings run, so they never go into the repository. Ends with 0 when nothing is WRONG, with 2 when a part could not run.
set -uo pipefail
[ $# -eq 1 ] || [ $# -eq 3 ] || { sed -n '2,8p' "$0"; exit 2; }
src="$(cd "$(dirname "$0")/.." && pwd)"; mkdir -p "$1"; out="$(cd "$1" && pwd)"; n="${N:-16}"; few=$((n > 4 ? n / 4 : 1)); before="${2:-}"; films="${3:-}"
[ -z "$(ls -A "$out")" ] || { echo "$out is not empty"; exit 2; }; [ -z "$films" ] || films="$(cd "$films" && pwd)" || exit 2
mkdir -p "$out/parts" "$out/again"; export DOTNET_ProcessorCount=2 DOTNET_CLI_TELEMETRY_OPTOUT=1 src out; began=$SECONDS
for p in tests/Api/ApiTest.csproj tests/Stage/Stage.csproj; do dotnet build -c Release -v quiet -nologo "$src/$p" || exit 2; done

# One line for each part that is done: exit code, seconds, kind|what.
part() {
  local where="$1" kind="${2%%|*}" what="${2#*|}" from=$SECONDS f code; f="$out/$where/$(printf %s "$2" | tr -c 'A-Za-z0-9' _).txt"
  case $kind in
    stage) ONLY="$what" timeout 900 dotnet "$src/bin/stage/Stage.dll" checks > "$f" 2>&1; code=$?; [ -s "$f" ] || code=99;;
    bows) timeout 900 dotnet "$src/bin/stage/Stage.dll" bows $what > "$f" 2>&1; code=$?;;
    api) timeout 900 dotnet "$src/bin/api/ApiTest.dll" $what > "$f" 2>&1; code=$?;;
    solver) nice -n 19 mono "$src/bin/solver.exe" "$what" > "$f" 2>&1; code=$?;;
    fast) IFS='|' read -r mode type seed count rough env <<< "$what"; env $env DOTNET_GCHeapHardLimit=0xC0000000 timeout 900 dotnet "$src/bin/stage/Stage.dll" "$mode" "$type" "$seed" "$count" "$rough" > "$f" 2>&1; code=$?
      # Wrong is a shape that is red, gone, crossing itself or never at rest, a warning, a session that broke off (by its 3 GB for one), and what breaks the owner's rules: a plain pull of one road end
      # that takes another one along (29 December 2026), or ramps of a kind that a plain change leaves unequal. The other marks are only shown, the worst of each kind first: tests/marks.py.
      if [ $code -le 1 ]; then code=0; grep -qE ' (RED|NOTHING|NO-REST|END-GONE|LOG|CROSSES|OTHER-END|UNEQUAL)( |$)' "$f" && code=1; fi;;
  esac; echo "$code $((SECONDS - from)) $2" >> "$out/$where.log"
}
export -f part
group() { local where="$1" many="$2"; tr '\n' '\0' | nice -n 19 xargs -0 -r -P "$many" -I{} bash -c 'part "$0" "$1"' "$where" {}; }
step() { echo "$(((SECONDS - began) / 60)) min: $1"; }

# These fail beside many others. Whole names, because ONLY takes each check that has the words in its name.
quiet='a pull of another size keeps what one ramp was changed with Shift
a slider keeps what one ramp was changed with Shift
on a new Turbine a flyover that is pulled with Shift moves
the middle of a road and the slider bend the ramps along, and all stay alike
a pulled road end takes the ramps on its side along, and nothing else'
checks="$(grep -m1 'foreach (var c in new (string name, Func<string> run)' "$src/tests/Stage/Checks.cs" | grep -oP '\("(?:[^"\\]|\\.)*", (?=[A-Z(])' | sed 's/^("//; s/", $//; s/\\"/"/g')"
[ "$(echo "$checks" | wc -l)" -ge 40 ] || { echo "the list of the stage checks was not found in Checks.cs"; exit 2; }
step "many at once"
{ echo "$checks" | grep -vxF "$quiet" | sed 's/^/stage|/'; for i in $(seq 0 63); do echo "api|short $i/64"; done; } | group parts "$n"
step "a few at once"
{ echo "$quiet" | sed 's/^/stage|/'; echo "api|quiet"; for t in Turbine Cloverleaf Stack; do for r in 0 12; do echo "bows|$t $r"; done; done; } | group parts "$few"
if [ -n "$films" ]; then
  step "big fast pulls"; sed 's/^/fast|/' "$src/tests/Stage/sessions.txt" | group parts "$((n / 2 > 0 ? n / 2 : 1))"
  if command -v mcs > /dev/null; then step "the solver"; mcs -langversion:latest -nowarn:0649 -out:"$src/bin/solver.exe" "$src"/tests/{SolverTest,BenchCases}.cs "$src"/src/Solver/*.cs > "$out/solver-build.txt" 2>&1 && for i in 0 1 2 3 4 5 6 7; do echo "solver|$i/8"; done | group parts "$((n / 2 > 0 ? n / 2 : 1))"; else echo "no mono, so no solver test"; fi
fi
step "what failed, by itself"
awk '$1 != 0' "$out/parts.log" | cut -d' ' -f3- | group again 1; touch "$out/again.log"

films_worse=0
if [ -n "$films" ]; then
  # Two builds side by side, each with half of the room. replay.sh repeats what looks worse twice before it counts.
  step "recorded pulls"; work="$out/films"; mkdir -p "$work"; mapfile -t files < <(find "$films" -maxdepth 1 \( -name 'pull-*.json' -o -name 'change-*.json' \) | sort); lots=$((n / 4 > 0 ? n / 4 : 1)); echo "${#files[@]} recordings"
  REPLAY_WORK="$work/builds" ONLY_BUILD=1 nice -n 19 "$src/tests/replay.sh" "$before" . "${files[0]}" > "$work/build.txt" 2>&1 || { films_worse=3; { echo "THE RECORDED PULLS DID NOT RUN: the two builds could not be made. $work/build.txt"; grep -E 'error|fatal' "$work/build.txt" | sort -u | head -5 | cut -c1-300; } > "$work/result.txt"; }
  if [ $films_worse -eq 0 ]; then
  play() { local lot="$1" side="$2"; shift 2; nice -n 19 dotnet "$out/films/builds/$side/bin/s.dll" pulls "$@" >> "$out/films/$side-$lot.txt" 2>> "$out/films/errors.txt"; }
  for ((k = 0; k < lots; k++)); do mine=(); for ((i = k; i < ${#files[@]}; i += lots)); do mine+=("${files[i]}"); done; [ ${#mine[@]} -eq 0 ] || for side in before after; do play $k $side "${mine[@]}" & done; done; wait
  cat "$work"/before-*.txt > "$work/before.txt"; cat "$work"/after-*.txt > "$work/after.txt"
  for again in 1 2; do
    mapfile -t worse < <(python3 "$src/tests/Replay/compare.py" "$work/before.txt" "$work/after.txt" --names); some=(); for f in "${files[@]}"; do for w in "${worse[@]}"; do case "$f" in *"$w"*) some+=("$f");; esac; done; done; [ ${#some[@]} -gt 0 ] || break
    step "${#some[@]} recordings again"; for side in before after; do play again$again $side "${some[@]}" & done; wait; cat "$work/before-again$again.txt" >> "$work/before.txt"; cat "$work/after-again$again.txt" >> "$work/after.txt"
  done
  python3 "$src/tests/Replay/compare.py" "$work/before.txt" "$work/after.txt" > "$work/result.txt"; films_worse=$?
  fi
  git -C "$src" worktree remove --force "$work/builds/before-tree" 2> /dev/null
fi

wrong="$(awk '$1 != 0' "$out/again.log" | cut -d' ' -f3- | sort)"; busy="$(awk '$1 == 0' "$out/again.log" | cut -d' ' -f3- | sort)"
{
  echo "commit $(git -C "$src" rev-parse --short=8 HEAD)$([ -z "$(git -C "$src" status --porcelain)" ] || echo ' with changes'), $(((SECONDS - began + 30) / 60)) min, $n at once, $(wc -l < "$out/parts.log") parts"
  echo "WRONG: $([ -z "$wrong" ] && echo 0 || echo "$wrong" | wc -l)"; [ -z "$wrong" ] || while read -r w; do echo "  $w"; f="$out/again/$(printf %s "$w" | tr -c 'A-Za-z0-9' _).txt"; grep -hE '^(FAILED|WRONG)|^  BAD.* (RED|NOTHING|NO-REST|END-GONE|LOG|CROSSES|OTHER-END|UNEQUAL)( |$)|^     LOG|OutOfMemory' "$f" | head -4 | cut -c1-300 | sed 's/^/      /'; done <<< "$wrong"
  echo "BUSY, wrong only beside others: $([ -z "$busy" ] && echo 0 || echo "$busy" | wc -l)"; [ -z "$busy" ] || while read -r w; do echo "  $w"; f="$out/parts/$(printf %s "$w" | tr -c 'A-Za-z0-9' _).txt"; grep -hE '^(FAILED|WRONG)|^  BAD.* (RED|NOTHING|NO-REST|END-GONE|LOG|CROSSES|OTHER-END|UNEQUAL)( |$)' "$f" | head -2 | cut -c1-300 | sed 's/^/      /'; done <<< "$busy"
  if [ -n "$films" ]; then python3 "$src/tests/marks.py" "$out"/parts/fast_*.txt; echo "Recorded pulls:"; cat "$work/result.txt"; fi
} | tee "$out/summary.txt"
[ "$films_worse" -ne 3 ] || exit 2; [ -z "$wrong" ] && [ "$films_worse" -ne 1 ]
