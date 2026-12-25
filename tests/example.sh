#!/usr/bin/env bash
# Builds and runs tests/Example.cs.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"; out="$here/bin"; mkdir -p "$out"
mcs -langversion:latest -nowarn:0649 -out:"$out/example.exe" "$here/tests/Example.cs" "$here"/src/Solver/*.cs
exec mono "$out/example.exe"
