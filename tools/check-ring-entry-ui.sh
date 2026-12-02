#!/usr/bin/env bash
# Issue #1424: the Ring entry dialogs (own text: Yes / No; another card's text: Proceed / Cancel, or Proceed alone afterwards).
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
dotnet build src/L5R.Client/L5R.Client.csproj --disable-build-servers -p:UseSharedCompilation=false -m:1 --nologo
mkdir -p artifacts/checks/ring-entry
"$GODOT" --headless --editor --path src/L5R.Client --import --quit > artifacts/checks/ring-entry/import.log 2>&1
"$GODOT" --path src/L5R.Client --resolution 1920x1080 -- --profile=ring-entry-check --capture="$L5R_PROJECT_ROOT/artifacts/checks/ring-entry/ring-entry.png" --capture-mode="published-ring-entry" > artifacts/checks/ring-entry/native.log 2>&1
rg 'RING_ENTRY_PASS' artifacts/checks/ring-entry/native.log
if rg -q 'ERROR:|SCRIPT ERROR:|Unhandled exception' artifacts/checks/ring-entry/native.log; then cat artifacts/checks/ring-entry/native.log; exit 1; fi
