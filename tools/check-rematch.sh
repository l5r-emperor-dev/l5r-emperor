#!/usr/bin/env bash
# Issue #1759: an online match in the real window: decks, rematches and leaving the room, against a server started here. Pictures go to artifacts/screenshots/rematch.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
l5r_port="${L5R_ROOM_PORT:-5219}"
l5r_log="artifacts/checks/rematch-$l5r_port"
mkdir -p artifacts/screenshots/rematch artifacts/checks
[ -n "${L5R_SKIP_BUILD:-}" ] || dotnet build src/L5R.Server/L5R.Server.csproj --nologo -v q
[ -n "${L5R_SKIP_BUILD:-}" ] || dotnet build src/L5R.Client/L5R.Client.csproj --nologo -v q
l5r_rooms="$(mktemp -d)"
dotnet src/L5R.Server/bin/Debug/net10.0/L5R.Server.dll --urls http://127.0.0.1:$l5r_port --L5R:StoragePath "$l5r_rooms" > "$l5r_log-server.log" 2>&1 &
l5r_server=$!
trap 'kill "$l5r_server" 2>/dev/null || true; rm -rf "$l5r_rooms"' EXIT
for _ in $(seq 1 40); do curl -sf http://127.0.0.1:$l5r_port/health > /dev/null && break; sleep 0.25; done
L5R_CAPTURE_DEADLINE=120 L5R_ROOM_SERVER=http://127.0.0.1:$l5r_port "$GODOT" --path "$L5R_PROJECT_ROOT/src/L5R.Client" --resolution 1672x941 -- --profile=rematch-check \
  --capture="$L5R_PROJECT_ROOT/artifacts/screenshots/rematch" --capture-mode=menu-rematch > "$l5r_log.log" 2>&1 || { cat "$l5r_log.log"; exit 1; }
if grep -qE 'SCRIPT ERROR:|Unhandled exception' "$l5r_log.log" || ! grep -q REMATCH_PASS "$l5r_log.log"; then cat "$l5r_log.log"; exit 1; fi
echo 'Online decks and rematches passed in the native window; inspect artifacts/screenshots/rematch.'
