#!/usr/bin/env bash
# #1801: a Follower's current Force shows on the card, and the mouseover of a Personality and a Follower names every bonus and penalty.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
mkdir -p artifacts/checks/stat-sources
dotnet build src/L5R.Client/L5R.Client.csproj --disable-build-servers -p:UseSharedCompilation=false -m:1 --nologo
"$GODOT" --headless --editor --path src/L5R.Client --import > artifacts/checks/stat-sources/import.log 2>&1
"$GODOT" --path src/L5R.Client --resolution 1920x1080 res://StatSourcesProbe.tscn -- --output="$L5R_PROJECT_ROOT/artifacts/checks/stat-sources/view.png" > artifacts/checks/stat-sources/view.log 2>&1 || true
if ! grep -q STAT_SOURCES_PASS artifacts/checks/stat-sources/view.log || grep -qE 'ERROR:|Unhandled exception' artifacts/checks/stat-sources/view.log; then cat artifacts/checks/stat-sources/view.log; exit 1; fi
grep STAT_SOURCES_PASS artifacts/checks/stat-sources/view.log
