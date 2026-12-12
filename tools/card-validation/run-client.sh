#!/usr/bin/env bash
# Issue #1530: the card sweep's client layer (src/L5R.Client/Main.CardSweepCapture.cs): plays every card by mouse clicks in the native client.
#   tools/card-validation/run-client.sh <out-dir> [seat] [resolution]
# Environment: L5R_CARD_SWEEP_CARDS=id,id (only these), L5R_CARD_SWEEP_LIMIT=N, L5R_CARD_SWEEP_DECKS_ONLY=1 (the preloaded decks' cards only).
# Resumable: cases already in <out-dir>/results-client.jsonl are skipped. A case that hangs ends the process; the next launch records it as HANG and goes on.
# Afterwards every native log is scanned for error lines between CASE_BEGIN and CASE_END (check C9).
set -uo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/../env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
out=$(cd "$(dirname "$1")" && pwd)/$(basename "$1"); seat=${2:-0}; resolution=${3:-1280x800}
mkdir -p "$out/client-logs"
dotnet build src/L5R.Client/L5R.Client.csproj --nologo --disable-build-servers -p:UseSharedCompilation=false -m:1 > "$out/client-logs/build.log" 2>&1 || { echo "client build failed"; exit 2; }
"$GODOT" --headless --editor --path src/L5R.Client --import > "$out/client-logs/import.log" 2>&1
for attempt in $(seq 1 400); do
  log="$out/client-logs/native-s$seat-$attempt.log"
  L5R_CARD_SWEEP_OUT="$out" L5R_CAPTURE_DEADLINE=36000 "$GODOT" --path src/L5R.Client --resolution "$resolution" -- --profile=card-sweep --capture="$out/client-logs/last.png" --capture-mode="published-reaction-flow-cardsweep-seat$seat" > "$log" 2>&1
  if grep -q "CARD_SWEEP_CLIENT_DONE" "$log"; then echo "client sweep finished (attempt $attempt)"; break; fi
  echo "client process ended early (attempt $attempt): $(grep -E 'CASE_HANG|CASE_BEGIN' "$log" | tail -1)"
done
python3 "$(dirname "${BASH_SOURCE[0]}")/scan-client-logs.py" "$out"
