#!/usr/bin/env bash
# arms.sh <out> <block> <offsets> <budget minutes> <workers an arm> name=rules ...   (issue #1820, docs/bots/orders/)
# Plays Highlander arms side by side against Hard over the player's own decks (L5R_DECKS_DIR, or .l5r-local/Decks of this checkout). Run it in a worktree nobody else uses.
# <out> is a full path. The decks are copied there at the start and then stay fixed, as does the commit: the same command goes on with a run that was stopped and refuses another commit.
# The decks are private: <out> stays out of Git. The bots' limits are in seconds, so leave the computer alone meanwhile. On a Mac it is kept awake.
set -euo pipefail
here=$(cd "$(dirname "$0")/../.." && pwd); cd "$here"
[ $# -ge 6 ] || { sed -n '2,5p' "$0" >&2; exit 2; }
out=$1; block=$2; offsets=$3; budget=$4; workers=$5; shift 5
for arm in "$@"; do case "$arm" in ?*=?*) ;; *) echo "arms: '$arm' is not name=rules" >&2; exit 2 ;; esac; done
case "$out" in /*|?:/*) ;; *) echo "arms: <out> must be a full path" >&2; exit 2 ;; esac
if pgrep -f 'Runner\.Listener' > /dev/null 2>&1; then echo "arms: the GitHub Actions runner is on, and a CI job would change the timing. Stop it first (docs/SELF_HOSTED_RUNNER.md)." >&2; exit 3; fi
if command -v caffeinate > /dev/null 2>&1; then caffeinate -i -w $$ & fi
# shellcheck source=/dev/null
source tools/env.sh
decks=${L5R_DECKS_DIR:?the folder with the decks}; python=$(command -v python3 || command -v python); commit=$(git rev-parse HEAD)
[ -z "$(git status --porcelain --untracked-files=no)" ] || { echo "arms: this checkout has changes that are not committed" >&2; exit 1; }
mkdir -p "$out"
if [ -f "$out/version.txt" ]; then
  grep -q "$commit" "$out/version.txt" || { echo "arms: $out was started on another commit: $(cat "$out/version.txt")" >&2; exit 1; }
  echo "going on with $out"
else
  "$python" tools/bots/copy_decks.py "$decks" "$out" src/L5R.Client/Content/preloaded-decks.json | tee "$out/decks.txt"
fi
dotnet build -c Release tests/L5R.AI.Tests > "$out/build.log" 2>&1 || { tail -5 "$out/build.log" >&2; exit 1; }
[ -f "$out/version.txt" ] || echo "$commit, $(uname -sm), decks $(git -C "$decks" rev-parse --short HEAD 2> /dev/null || echo unversioned), started $(date -u +%Y-%m-%dT%H:%MZ)" > "$out/version.txt"
cat "$out/version.txt"
export DOTNET_gcConcurrent=0; pids=(); trap 'kill "${pids[@]}" 2> /dev/null || true' EXIT; trap 'exit 130' INT TERM
for arm in "$@"; do
  name=${arm%%=*}
  L5R_HL_RULES=${arm#*=} L5R_TOURN_CHAL=highlander L5R_TOURN_OPP=hard L5R_TOURN_PAIRING=independent L5R_TOURN_MODE=dev L5R_TOURN_SEED_START=$block L5R_TOURN_SEEDS=1 \
  L5R_TOURN_OFFSETS=$offsets L5R_TOURN_BUDGET=$budget L5R_TOURN_WORKERS=$workers L5R_TOURN_SHUFFLE=1 L5R_TOURN_DECKS=$out/decks.json L5R_TOURN_RESUME=1 \
  L5R_TOURN_OUT=$out/$name L5R_TOURN_LOG=$out/logs-$name L5R_TOURN_LOG_ONLY=lost \
  dotnet tests/L5R.AI.Tests/bin/Release/net10.0/L5R.AI.Tests.dll --filter bot-tournament >> "$out/$name.out" 2>&1 & pids+=($!)
done
failed=0; for pid in "${pids[@]}"; do wait "$pid" || failed=1; done
echo "ended $(date -u +%Y-%m-%dT%H:%MZ)"; exit $failed
