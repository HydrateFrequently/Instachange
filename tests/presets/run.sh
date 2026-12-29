#!/usr/bin/env bash
# Draws the icons of the squares in the panel anew and writes down their sizes (src/Tool/PresetShapes.cs), from what the solver makes of src/Tool/Presets.cs. Needs the .NET SDK 8 and Python 3, not the game. Run it when that list changes or a type gets another shape.
#   STARTS=1 tests/presets/run.sh   only the shapes with which the types begin
#   ONLY="Road above" tests/presets/run.sh   only the squares with this name, or of the type with this name
set -euo pipefail
here="$(cd "$(dirname "$0")/../.." && pwd)"; plans="$here/obj/presets/plans"
dotnet build -c Release -v quiet -nologo "$here/tests/presets/Pre.csproj"
rm -rf "$plans"; parts=4; jobs=()
for ((i = 0; i < parts; i++)); do dotnet "$here/bin/presets/Pre.dll" "$plans" "$i/$parts" & jobs+=($!); done
for job in "${jobs[@]}"; do wait "$job"; done
python3 "$here/tests/presets/draw.py" "$plans" "$here/src/UI/icons" "$here/src/Tool/PresetShapes.cs" ${STARTS:+some} ${ONLY:+some}
