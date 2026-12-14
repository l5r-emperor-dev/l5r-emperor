#!/usr/bin/env bash
# Issue #1549: the "Show available actions" menu (native, mouse only). "menu" opens it in each phase and window and begins actions from it (Daigotsu Yutaka's return from the dead
# pile among them); "replay" plays one of Mendon's long Kyuden Kitsune games with every one of his commands begun from the menu (about three minutes) and prints its cost.
# Usage: bash tools/check-available-actions-ui.sh [menu] [replay]   (default: menu)
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
out=artifacts/checks/available-actions; mkdir -p "$out"
dotnet build src/L5R.Client/L5R.Client.csproj --nologo --disable-build-servers -p:UseSharedCompilation=false -m:1 > "$out/build.log"
"$GODOT" --headless --editor --path src/L5R.Client --import > "$out/import.log" 2>&1
specs=("$@"); if [ "${#specs[@]}" -eq 0 ]; then specs=(menu); fi
for spec in "${specs[@]}"; do
  case "$spec" in
    menu) mode=published-reaction-flow-available-seat0; pass=AVAILABLE_ACTIONS_PASS ;;
    replay) mode=published-reaction-flow-availreplay-reduced-seat0; pass=AVAILABLE_REPLAY_PASS ;;
    *) echo "unknown spec $spec" >&2; exit 2 ;;
  esac
  L5R_PROJECT_ROOT="$L5R_PROJECT_ROOT" "$GODOT" --path src/L5R.Client --resolution 1920x1080 -- --profile=available-actions-check --capture="$L5R_PROJECT_ROOT/$out/$spec.png" --capture-mode="$mode" > "$out/$spec.log" 2>&1
  if rg -q 'ERROR:|SCRIPT ERROR:|Unhandled exception' "$out/$spec.log" || ! rg -q "$pass" "$out/$spec.log"; then cat "$out/$spec.log"; exit 1; fi
  rg 'AVAILABLE_REPLAY|AVAILABLE_ACTIONS_PASS' "$out/$spec.log"
  echo "Available actions native: $spec passed"
done
