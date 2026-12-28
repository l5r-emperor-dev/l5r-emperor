#!/usr/bin/env bash
# Issue #1726: the question asked before an action whose change of control Loyal will refuse (Continue / Go back).
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
dotnet build src/L5R.Client/L5R.Client.csproj --disable-build-servers -p:UseSharedCompilation=false -m:1 --nologo
mkdir -p artifacts/checks/control-warning
"$GODOT" --headless --editor --path src/L5R.Client --import --quit > artifacts/checks/control-warning/import.log 2>&1
"$GODOT" --path src/L5R.Client --resolution 1920x1080 -- --profile=control-warning-check --capture="$L5R_PROJECT_ROOT/artifacts/checks/control-warning/control-warning.png" --capture-mode="published-control-warning" > artifacts/checks/control-warning/native.log 2>&1
rg 'CONTROL_WARNING_PASS' artifacts/checks/control-warning/native.log
if rg -q 'ERROR:|SCRIPT ERROR:|Unhandled exception' artifacts/checks/control-warning/native.log; then cat artifacts/checks/control-warning/native.log; exit 1; fi
