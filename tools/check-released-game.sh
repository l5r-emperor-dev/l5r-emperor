#!/usr/bin/env bash
# Issue #1718: before a server is updated, the last released game plays a whole match on it. deploy/released-game.txt names the commit of that game; change it when a new game is released.
#   tools/check-released-game.sh             the released game on a server built from this checkout
#   tools/check-released-game.sh COMMIT      another game (any commit from online version 7 on)
# A server that shuts the released game out on purpose (OnlineVersion.OldestAccepted) passes too, when that game is told it is out of date, and the last line says so.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
cd "$L5R_PROJECT_ROOT"
l5r_game="${1:-$(sed -n '/^[0-9a-f]\{40\}$/p' deploy/released-game.txt)}"
[ -n "$l5r_game" ] || { echo "deploy/released-game.txt names no commit." >&2; exit 2; }
git cat-file -e "$l5r_game^{commit}" 2>/dev/null || git fetch --quiet --depth 1 origin "$l5r_game"
l5r_work="$(mktemp -d)"; l5r_port="${L5R_ROOM_PORT:-5229}"; l5r_server=""
l5r_end() { [ -z "$l5r_server" ] || kill "$l5r_server" 2>/dev/null || true; wait 2>/dev/null || true; rm -rf "$l5r_work"; }
trap l5r_end EXIT
mkdir "$l5r_work/game"
# Only what the connection and the engine are built from; the art stays behind.
git archive "$l5r_game" Directory.Build.props Directory.Build.targets src/L5R.Core content/deck-pool.json content/printed-text.json content/published \
  src/L5R.Client/MatchDuelFlow.cs src/L5R.Client/MatchSession.cs src/L5R.Client/MatchSession.Autosave.cs src/L5R.Client/CrashBundle.cs | tar -x -C "$l5r_work/game"
l5r_path() { if command -v cygpath > /dev/null; then cygpath -m "$1"; else echo "$1"; fi; }
dotnet build src/L5R.Server/L5R.Server.csproj -c Release --nologo -v q -o "$(l5r_path "$l5r_work/server")" > "$l5r_work/server-build.log" || { cat "$l5r_work/server-build.log"; exit 1; }
cp -r tools/ReleasedGame "$l5r_work/player"; rm -rf "$l5r_work/player/bin" "$l5r_work/player/obj"
dotnet build "$(l5r_path "$l5r_work/player")/ReleasedGame.csproj" -c Release --nologo -v q -p:GameRoot="$(l5r_path "$l5r_work/game")" -o "$(l5r_path "$l5r_work/played")" > "$l5r_work/player-build.log" || { cat "$l5r_work/player-build.log"; exit 1; }
# These players move faster than any person, so the limit on messages is lifted here.
L5R__MaxMessagesPerTenSeconds=100000 dotnet "$l5r_work/server/L5R.Server.dll" --urls "http://127.0.0.1:$l5r_port" --L5R:StoragePath "$(l5r_path "$l5r_work/rooms")" > "$l5r_work/server.log" 2>&1 &
l5r_server=$!
for _ in $(seq 1 60); do curl -sf -o /dev/null "http://127.0.0.1:$l5r_port/health" && break; sleep 0.25; done
l5r_status=0
dotnet "$l5r_work/played/ReleasedGame.dll" "http://127.0.0.1:$l5r_port" || l5r_status=$?
case "$l5r_status" in
  0) echo "The released game (${l5r_game:0:8}) plays on this server." ;;
  3) echo "This server shuts the released game (${l5r_game:0:8}) out, and the game says so. Release a new game together with it." ;;
  *) tail -20 "$l5r_work/server.log"; echo "The released game (${l5r_game:0:8}) does not play on this server: do not update the server." >&2; exit 1 ;;
esac
