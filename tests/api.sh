#!/usr/bin/env bash
# Tests the interface for other mods (src/Api) outside the game, with a made-up city. Needs the .NET SDK 8, not the game. Arguments are words in the names of the tests to run, or a part such as 3/40.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
dotnet build -c Release -v quiet -nologo "$here/tests/Api/ApiTest.csproj"
exec dotnet "$here/bin/api/ApiTest.dll" "$@"
