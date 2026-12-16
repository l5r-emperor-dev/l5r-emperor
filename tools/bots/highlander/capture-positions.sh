#!/usr/bin/env bash
# Highlander interview (issue #1560): show a recorded practice game at chosen decisions in the native client, from the acting seat (or a named one).
#   tools/bots/highlander/capture-positions.sh <replay file in replays/games | path> <i[:seat],...> <out dir>
# <i> is the 0-based command index (the "i" of a position record from --filter highlander-extract); the image is taken just before that command.
# Writes <out dir>/<game>-<i>-s<seat>.png at 1920x1080 and, during a battle, <game>-<i>-s<seat>-battle.png. L5R_POS_NO_BUILD=1 skips the client build.
set -euo pipefail
if [ $# -lt 3 ]; then sed -n 2,5p "$0" >&2; exit 2; fi
replay="$1"; stops="$2"; mkdir -p "$3"; out="$(cd "$3" && pwd)"
source "$(dirname "${BASH_SOURCE[0]}")/../../env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
if [ "${L5R_POS_NO_BUILD:-0}" != 1 ]; then
  dotnet build src/L5R.Client/L5R.Client.csproj --nologo --disable-build-servers -p:UseSharedCompilation=false -m:1 -v q > "$out/build.log"
  "$GODOT" --headless --editor --path src/L5R.Client --import > "$out/import.log" 2>&1
fi
name="$(basename "$replay" .json)"; log="$out/$name.log"
L5R_PROJECT_ROOT="$L5R_PROJECT_ROOT" L5R_POS_REPLAY="$replay" L5R_POS_STOPS="$stops" "$GODOT" --path src/L5R.Client --resolution 1920x1080 -- --profile=replay-position \
  --capture="$out/$name.png" --capture-mode=published-reaction-flow-replaypos-reduced > "$log" 2>&1 || { cat "$log"; exit 1; }
if grep -Eq 'ERROR:|SCRIPT ERROR:|Unhandled exception' "$log" || ! grep -q REPLAY_POSITION_PASS "$log"; then cat "$log"; exit 1; fi
grep REPLAY_POSITION "$log"
