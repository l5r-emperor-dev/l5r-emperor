#!/usr/bin/env bash
# par.sh <seed-start> <seeds> <baseline-name> <jobs> name=rules ...   runs the baseline (c2 with $TUNED) then the variants, <jobs> at a time; appends paired comparisons to summary.txt
# Issue #1394 (B2): stopping par.sh stops every arm it started; the baseline is reused only when it was run on the same block with the same rules; the cores are shared among the jobs
# (L5R_TOURN_WORKERS, unless set), so side-by-side arms do not starve each other's wall-clock-limited searches.
cd "$(dirname "$0")/../.."; start=$1; seeds=$2; base=$3; jobs=$4; shift 4
# Stop exactly what this script started: every arm it launched and their children (dotnet run does not pass a signal on to the arena it runs).
# Issue #1409: Git Bash on Windows has no pgrep; its ps -ef lists every child (native dotnet and Godot processes too) with its parent, so the tree is found either way.
children() { pgrep -P "$1" 2>/dev/null || ps -ef 2>/dev/null | awk -v p="$1" 'NR > 1 && $3 == p { print $2 }'; }
killtree() { local p; for p in $(children "$1"); do killtree "$p"; done; kill "$1" 2>/dev/null; }
stop() { trap - INT TERM EXIT; for p in $(jobs -p); do killtree "$p"; done; }
trap 'stop; exit 130' INT; trap 'stop; exit 143' TERM; trap stop EXIT
mkdir -p artifacts/bots
cores=$(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 4)
export L5R_TOURN_WORKERS=${L5R_TOURN_WORKERS:-$(( (cores - 1) / jobs > 0 ? (cores - 1) / jobs : 1 ))}
stamp="start=$start seeds=$seeds rules=${TUNED:-}"
if [ ! -f "artifacts/bots/$base.json" ] || [ "$(cat "artifacts/bots/$base.args" 2>/dev/null)" != "$stamp" ]; then
  # In the background and waited for, so a stop signal is handled at once rather than after the whole baseline.
  tools/bots/run_arm.sh "$base" c2 "$start" "$seeds" "${TUNED:-}" >/dev/null & wait $! && echo "$stamp" > "artifacts/bots/$base.args"
fi
one() {
  local name=${1%%=*} rules=${1#*=}
  tools/bots/run_arm.sh "$name" c2 "$start" "$seeds" "$rules" >/dev/null || true
  tools/bots/compare_arm.sh "artifacts/bots/$base.json" "$name" "$rules"
}
for spec in "$@"; do
  while [ "$(jobs -rp | wc -l)" -ge "$jobs" ]; do sleep 5; done
  one "$spec" &
done
wait
trap - EXIT
