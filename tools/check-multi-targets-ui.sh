#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
mkdir -p artifacts/checks/multi-targets
dotnet build src/L5R.Client/L5R.Client.csproj --nologo --disable-build-servers -p:UseSharedCompilation=false -m:1 > artifacts/checks/multi-targets/build.log
"$GODOT" --headless --editor --path src/L5R.Client --import > artifacts/checks/multi-targets/import.log 2>&1
specs=('1920x1080 normal' '1280x800 reduced' '1440x900 payclicks' '1440x900 tachikaze' '1440x900 hiddenweapons' '1440x900 foundries' '1440x900 finalconfrontation') # payclicks: issue #1505; tachikaze: issue #1572; hiddenweapons, foundries: issue #1578; finalconfrontation: issue #1600
if [ "$#" -gt 0 ]; then specs=("$@"); fi
for spec in "${specs[@]}"; do
  read -r resolution mode <<< "$spec"
  "$GODOT" --path src/L5R.Client --resolution "$resolution" -- --profile=multi-targets-check --capture="$L5R_PROJECT_ROOT/artifacts/checks/multi-targets/$mode.png" --capture-mode="published-multi-targets-$mode" > "artifacts/checks/multi-targets/$mode.log" 2>&1
  rg -q 'MULTI_TARGETS_PASS' "artifacts/checks/multi-targets/$mode.log"
  if [ "$mode" = finalconfrontation ]; then rg -q FINAL_CONFRONTATION_PASS "artifacts/checks/multi-targets/$mode.log"; fi
  if rg -q 'ERROR:|SCRIPT ERROR:|Unhandled exception' "artifacts/checks/multi-targets/$mode.log"; then cat "artifacts/checks/multi-targets/$mode.log";exit 1;fi
  echo "Multiple-target chooser native: $mode passed"
done
