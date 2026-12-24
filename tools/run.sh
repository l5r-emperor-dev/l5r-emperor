#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
cd "$L5R_PROJECT_ROOT"
export MSBUILDDISABLENODEREUSE=1
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
if [ ! -x "$GODOT" ] || ! command -v dotnet >/dev/null; then
  echo 'Install the project tools first: python tools/bootstrap.py --install (or put the shared Godot in ~/tools/godot, or set L5R_GODOT; see docs/PITFALLS.md)' >&2
  exit 1
fi
l5r_python="${L5R_PYTHON:-}"
if [ -z "$l5r_python" ]; then
  # Finder/Terminal may inherit Apple's Python 3.9 before Homebrew in PATH.
  # Use an installed project-compatible runtime, without installing anything.
  # A shortcut started from Explorer can inherit a PATH from before Python was installed, so also look in the usual Windows install folders.
  l5r_windows_pythons=(); for l5r_dir in "${LOCALAPPDATA:-}"/Python/pythoncore-*/python.exe "${LOCALAPPDATA:-}"/Programs/Python/Python3*/python.exe; do [ -f "$l5r_dir" ] && l5r_windows_pythons+=("$l5r_dir"); done
  for l5r_candidate in "$L5R_PROJECT_ROOT/.venv/bin/python3" /opt/homebrew/bin/python3 /usr/local/bin/python3 python3 python ${l5r_windows_pythons[@]+"${l5r_windows_pythons[@]}"}; do
    if command -v "$l5r_candidate" >/dev/null && "$l5r_candidate" -c 'import sys; sys.exit(sys.version_info < (3, 12))' 2>/dev/null; then
      l5r_python="$l5r_candidate"; break
    fi
  done
fi
if [ -z "$l5r_python" ] || ! "$l5r_python" -c 'import sys; sys.exit(sys.version_info < (3, 12))' 2>/dev/null; then
  echo 'Python 3.12 or newer is required. Install it or set L5R_PYTHON to its executable.' >&2
  exit 1
fi
"$l5r_python" tools/ensure_catalogue_art.py
dotnet build src/L5R.Client/L5R.Client.csproj --disable-build-servers -p:UseSharedCompilation=false -m:1 --nologo
# Keep both arrays nonempty for macOS's Bash 3.2 with nounset enabled.
l5r_engine_args=(--path "$L5R_PROJECT_ROOT/src/L5R.Client")
l5r_game_args=(--)
while [ "$#" -gt 0 ]; do
  case "$1" in
    --profile=*) l5r_game_args+=("$1") ;;
    --) shift; l5r_game_args+=("$@"); break ;;
    *) l5r_engine_args+=("$1") ;;
  esac
  shift
done
# Issue #1678: Play Latest.command asks for this, so its command window closes once the game is starting.
if [ "${L5R_HIDE_CONSOLE:-0}" = 1 ] && [ -n "${L5R_LAUNCH_LOG:-}" ] && [ "${OS:-}" = Windows_NT ]; then
  exec "$l5r_python" tools/launch_hidden.py "$L5R_LAUNCH_LOG" "$GODOT" "${l5r_engine_args[@]}" "${l5r_game_args[@]}"
fi
exec "$GODOT" "${l5r_engine_args[@]}" "${l5r_game_args[@]}"
