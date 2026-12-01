#!/usr/bin/env bash
# Issue #1394 (work package 3): native check that dialogs closed with Escape are freed (C1), a barred dialog closed with Escape lets the next one show (C2), and a seat switched in a duel
# does not leave later quick-start matches without their bot (C3). Requires a graphical desktop.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
out=artifacts/checks/long-session; mkdir -p "$out"
dotnet build src/L5R.Client/L5R.Client.csproj --nologo > "$out/build.log"
"$GODOT" --headless --editor --path src/L5R.Client --import > "$out/import.log" 2>&1
"$GODOT" --path src/L5R.Client --resolution 1280x800 -- --profile=long-session-check --capture="$L5R_PROJECT_ROOT/$out/long-session.png" --capture-mode=published-long-session > "$out/run.log" 2>&1 || true
grep -E 'LONG_SESSION' "$out/run.log"
grep -q 'LONG_SESSION_PASS' "$out/run.log"
echo "Long session native: passed"
