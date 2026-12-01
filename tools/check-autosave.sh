#!/usr/bin/env bash
# Issue #1394 (S1): native check that a practice survives a crash. Run 1 plays part of a match and kills its own process; run 2 resumes the save and must stand at exactly the same position.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
out=artifacts/checks/autosave; mkdir -p "$out"
dotnet build src/L5R.Client/L5R.Client.csproj --nologo > "$out/build.log"
"$GODOT" --headless --editor --path src/L5R.Client --import > "$out/import.log" 2>&1
run() { "$GODOT" --path src/L5R.Client --resolution 1280x800 -- --profile=autosave-check --capture="$L5R_PROJECT_ROOT/$out/$1.png" --capture-mode="published-autosave-$1" > "$out/$1.log" 2>&1 || true; }
run crash; run resume
crashed=$(grep -o 'AUTOSAVE_STATE: .*' "$out/crash.log" || true); resumed=$(grep -o 'AUTOSAVE_RESUMED: .*' "$out/resume.log" || true)
echo "$crashed"; echo "$resumed"
want=$(sed -E 's/AUTOSAVE_STATE: (digest [^ ]+ version [0-9]+ seat [0-9]).*/\1/' <<< "$crashed")
[ -n "$crashed" ] && grep -q "exists True $want level Moderate tiles [1-9]" <<< "$resumed"
echo "Autosave native: passed"
