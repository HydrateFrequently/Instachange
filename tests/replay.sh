#!/usr/bin/env bash
# Repeats pulls and other changes that were recorded in the game (src/Test/Reel.cs) with the real tool of two builds, and says where the second one is worse than the first. Needs the .NET SDK 8, or a newer one with DOTNET_ROLL_FORWARD=Major, and python3, not the game.
#   tests/replay.sh <commit before> <commit after, or . for the files as they are> <recorded: pull-*.json, change-*.json ...>
# TUNE="room=0" sets a slider of the tuning window in both builds, where they have it.
# LOOK=0 presses buttons of the panel at once instead of two seconds after the interchange stands. ONLY_BUILD=1 builds both in REPLAY_WORK and runs nothing. SAY=1 tells the sizes before and after each pull.
# REPLAY_MODE=session makes them one on top of the other, as they were played: that finds states that nothing gets out of. Then nothing is repeated, because each run goes its own way.
# The recordings hold the land of somebody's city, so they never go into the repository. A pull that looks worse is repeated before it counts. Ends with 1 when something got worse, with 2 when only this script failed on some.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"; before="$1"; after="$2"; shift 2; files=(); for f in "$@"; do files+=("$(realpath "$f")"); done
mode="${REPLAY_MODE:-pulls}"; work="${REPLAY_WORK:-$(mktemp -d)}"; mkdir -p "$work"; work="$(cd "$work" && pwd)"
build() { # name, commit
  local tree="$here" sign from; if [ "$2" != . ]; then tree="$work/$1-tree"; if [ -d "$tree" ]; then git -C "$tree" checkout -q --detach "$(git -C "$here" rev-parse "$2^{commit}")"; else git -C "$here" worktree add -q --detach "$tree" "$2"; fi; fi; echo "$1: $(git -C "$tree" log -1 --format='%h %s')"; sign="V$(git -C "$tree" rev-parse --short=8 HEAD)"; grep -qs "partial void Kinds(" "$tree"/src/Mod/*.cs || sign="$sign;BEFORE_KINDS"; mkdir -p "$work/$1"
  # Each build with the stand-ins of its own time, because newer ones know things that an older mod doesn't have. A version from before them, or with too old ones, gets today's.
  for from in "$tree" "$here"; do [ -f "$from/tests/Stage/Player.cs" ] || continue; rm -rf "$work/$1/bin" "$work/$1/obj"; cat > "$work/$1/s.csproj" <<X
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><NoWarn>\$(NoWarn);CS0649;CS0169;CS0414;CS8981;CS0660;CS0661;CS0108</NoWarn><TargetFramework>net8.0</TargetFramework><OutputType>Exe</OutputType><LangVersion>12.0</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems><InvariantGlobalization>true</InvariantGlobalization><DefineConstants>$sign</DefineConstants></PropertyGroup><ItemGroup><Compile Include="$here/tests/Replay/Run.cs;$from/tests/Stage/Game.cs;$from/tests/Stage/Mod.cs;$from/tests/Stage/Player.cs;$from/tests/Api/FakeCity.cs;$tree/src/Tool/**/*.cs;$tree/src/Api/**/*.cs;$tree/src/Solver/**/*.cs;$tree/src/Mod/InterchangeTool.cs;$tree/src/Mod/Wrong*.cs;$tree/src/Mod/Menu.cs;$tree/src/Mod/Prefabs.cs;$tree/src/Mod/Panels.cs;$tree/src/Mod/Hand.cs;$tree/src/Mod/Arrows3D.cs"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>
X
    if (cd "$work/$1" && dotnet build -c Release -v quiet -nologo -o bin s.csproj 1>&2); then return; fi; [ "$from" = "$here" ] || echo "$1: its own stand-ins do not fit, so today's" 1>&2
  done; echo "$1 can't be built" 1>&2; exit 3
}
build before "$before"; build after "$after"
[ -n "${ONLY_BUILD:-}" ] && exit 0; both() { dotnet "$work/before/bin/s.dll" "$mode" "$@" >> "$work/before.txt" & dotnet "$work/after/bin/s.dll" "$mode" "$@" >> "$work/after.txt" & wait; } # side by side, so that both have the same computer
rm -f "$work/before.txt" "$work/after.txt"; both "${files[@]}"
[ "$mode" = session ] || for again in 1 2; do mapfile -t worse < <(python3 "$here/tests/Replay/compare.py" "$work/before.txt" "$work/after.txt" --names); [ ${#worse[@]} -gt 0 ] || break; some=(); for f in "${files[@]}"; do for w in "${worse[@]}"; do case "$f" in *"$w"*) some+=("$f");; esac; done; done; both "${some[@]}"; done
echo "Lines of both: $work/before.txt, $work/after.txt"; python3 "$here/tests/Replay/compare.py" "$work/before.txt" "$work/after.txt"
