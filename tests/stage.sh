#!/usr/bin/env bash
# Runs the player's real tool and panel (src/Mod/InterchangeTool.cs, Panels.cs) outside the game, on a stand-in for the game and a made-up city. Needs the .NET SDK 8, or a newer one with DOTNET_ROLL_FORWARD=Major, not the game.
#   tests/stage.sh                    what was found before must not come back
#   tests/stage.sh 11 270 12 Turbine  somebody clicks by chance: the seed, the seconds, how rough the land is in metres, and how the name of the type begins (all types without it)
#   tests/stage.sh chains Turbine 1 3 14 12  the chains of changes that the test in the game makes: the type or "all", the first number, how many chains, changes in each, how rough the land is
#   tests/stage.sh bows Turbine 0  what the test in the game does with road ends and big fast pulls: words in the name of the case or "all", how rough the land is
# TRACE=1 says more when the map stays empty without a reason, SAY=1 names each change, REFUSE=0.2 lets the game refuse every fifth plan, KEEP=1 keeps what the recorder of the test builds has written.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
dotnet build -c Release -v quiet -nologo "$here/tests/Stage/Stage.csproj"
exec dotnet "$here/bin/stage/Stage.dll" "${@:-checks}"
