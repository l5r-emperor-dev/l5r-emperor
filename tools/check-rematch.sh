#!/usr/bin/env bash
# Issue #1759: an online match in the real window: decks, rematches and leaving the room, against a server started here. Pictures go to artifacts/screenshots/rematch.
# Issue #1764: "check-rematch.sh version" shows instead what the player sees when the game and the server are different versions.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
l5r_check="${1:-rematch}"
case "$l5r_check" in rematch|version) ;; *) echo "Usage: bash tools/check-rematch.sh [rematch|version]" >&2; exit 2 ;; esac
l5r_port="${L5R_ROOM_PORT:-5219}"
l5r_log="artifacts/checks/$l5r_check-$l5r_port"
mkdir -p "artifacts/screenshots/$l5r_check" artifacts/checks
[ -n "${L5R_SKIP_BUILD:-}" ] || dotnet build src/L5R.Server/L5R.Server.csproj --nologo -v q
[ -n "${L5R_SKIP_BUILD:-}" ] || dotnet build src/L5R.Client/L5R.Client.csproj --nologo -v q
l5r_rooms="$(mktemp -d)"
dotnet src/L5R.Server/bin/Debug/net10.0/L5R.Server.dll --urls http://127.0.0.1:$l5r_port --L5R:StoragePath "$l5r_rooms" > "$l5r_log-server.log" 2>&1 &
l5r_server=$!
trap 'kill "$l5r_server" 2>/dev/null || true; rm -rf "$l5r_rooms"' EXIT
for _ in $(seq 1 40); do curl -sf http://127.0.0.1:$l5r_port/health > /dev/null && break; sleep 0.25; done
L5R_CAPTURE_DEADLINE=120 L5R_ROOM_SERVER=http://127.0.0.1:$l5r_port "$GODOT" --path "$L5R_PROJECT_ROOT/src/L5R.Client" --resolution 1672x941 -- --profile="$l5r_check-check" \
  --capture="$L5R_PROJECT_ROOT/artifacts/screenshots/$l5r_check" --capture-mode="menu-$l5r_check" > "$l5r_log.log" 2>&1 || { cat "$l5r_log.log"; exit 1; }
if grep -qE 'SCRIPT ERROR:|Unhandled exception' "$l5r_log.log" || ! grep -qE "REMATCH_PASS|VERSION_PASS" "$l5r_log.log"; then cat "$l5r_log.log"; exit 1; fi
echo "Online play ($l5r_check) passed in the native window; inspect artifacts/screenshots/$l5r_check."
