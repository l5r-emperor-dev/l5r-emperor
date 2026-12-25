#!/usr/bin/env bash
# Stage 1. Run from the repository root with the pre-built Release AI test runner.
# One output directory per model, sample and block. Resume only identical unfinished work.
set -euo pipefail
source tools/env.sh
part=${1:?speed, behaviour or strength}
block=${2:?registered seed block}
out=${3:?output directory}
pilot=${4:-proxysearch}
[[ "$block" =~ ^[0-9]+$ && "$pilot" =~ ^[a-z0-9]+$ ]] && ((block >= 13000 && block % 100 == 0)) ||
    { echo "Invalid block or pilot" >&2; exit 2; }
runner=(dotnet tests/L5R.AI.Tests/bin/Release/net10.0/L5R.AI.Tests.dll --filter)
mkdir -p "$out"
# Do not inherit trial-only deck filters, oracle switches, instrumentation or alternative rule names.
for name in ${!L5R_TOURN_@} ${!L5R_PX_@} ${!L5R_HL_@}; do unset "$name"; done
export L5R_TOURN_AUDIT=1 L5R_TOURN_SEED_START="$block" L5R_TOURN_SEEDS=1 L5R_TOURN_RESUME=1
export L5R_TOURN_PAIRING=same L5R_TOURN_MODE=dev
export L5R_PX_BLOCK="$block" L5R_PX_PILOT="$pilot"
pids=()
start_arm() {
    L5R_TOURN_CHAL="$1" L5R_TOURN_OPP="$2" L5R_TOURN_OUT="$out/$1" \
        "${runner[@]}" bot-tournament > "$out/$1.log" 2>&1 &
    pids+=("$!")
}
date -u
case "$part" in
    speed)
        export L5R_TOURN_WORKERS=3 L5R_TOURN_BUDGET=5 L5R_TOURN_OFFSETS=1,5
        start_arm contender contender
        start_arm proxy proxy
        ;;
    behaviour)
        L5R_PX_ARENA="$out" "${runner[@]}" proxy-pairs > "$out/pairs.log" 2>&1
        ;;
    strength)
        export L5R_TOURN_WORKERS=3 L5R_TOURN_BUDGET=9
        start_arm hard hard
        start_arm proxy hard
        start_arm "$pilot" hard
        ;;
    *) echo "Unknown sample" >&2; exit 2 ;;
esac
failed=0
if (( ${#pids[@]} )); then
    for pid in "${pids[@]}"; do wait "$pid" || failed=1; done
fi
date -u
((failed == 0)) || { echo "Check the arm logs" >&2; exit 1; }
python3 tools/bots/proxy/arena.py "$part" "$out" "$block" --pilot "$pilot" | tee "$out/results.log"
