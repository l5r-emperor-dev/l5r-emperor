#!/usr/bin/env bash
# Issue #1394 (S4): native check that a failure while the table is redrawn leaves the table drawn, writes a crash report and tells the player. Requires a graphical desktop.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
out=artifacts/checks/render-fault; mkdir -p "$out"
dotnet build src/L5R.Client/L5R.Client.csproj --nologo > "$out/build.log"
"$GODOT" --headless --editor --path src/L5R.Client --import > "$out/import.log" 2>&1
"$GODOT" --path src/L5R.Client --resolution 1280x800 -- --profile=render-fault-check --capture="$L5R_PROJECT_ROOT/$out/render-fault.png" --capture-mode=published-render-fault > "$out/run.log" 2>&1 || true
grep -E 'RENDER_FAULT' "$out/run.log"
grep -q 'RENDER_FAULT_PASS' "$out/run.log"
echo "Render fault native: passed"
