#!/usr/bin/env bash
# run_arm.sh <out-name> <arm> <seed-start> [seeds] [rules for c2]   (issue #1185 tuning loop; writes artifacts/bots/<out-name>.{json,md,out,games.jsonl} and logs-<out-name>/)
# Issue #1394 (B1, B2): an earlier result of the same name is removed first, so a failed run can never be read as this one; each finished game is in <out-name>.games.jsonl as it
# happens, and L5R_TOURN_RESUME=1 continues a run that was stopped (same name, same settings). Per-game logs are written only for games the challenger did not win
# (L5R_TOURN_LOG_ONLY=lost, about 50 MB less per arm); L5R_TOURN_LOG_ONLY=all keeps every game's log.
set -euo pipefail
name=$1; arm=$2; start=$3; seeds=${4:-1}; rules=${5:-}
cd "$(dirname "$0")/../.."
mkdir -p artifacts/bots
rm -f "artifacts/bots/$name.json" "artifacts/bots/$name.md"
L5R_C2="$rules" L5R_TOURN_CHAL=$arm L5R_TOURN_PAIRING=independent L5R_TOURN_MODE=${L5R_TOURN_MODE:-dev} L5R_TOURN_SEED_START=$start L5R_TOURN_SEEDS=$seeds \
  L5R_TOURN_OUT=artifacts/bots/$name L5R_TOURN_LOG=artifacts/bots/logs-$name L5R_TOURN_LOG_ONLY=${L5R_TOURN_LOG_ONLY:-lost} \
  bash -c 'source tools/env.sh && dotnet run -c Release --no-build --project tests/L5R.AI.Tests -- --filter bot-tournament' > artifacts/bots/$name.out 2>&1
test -f "artifacts/bots/$name.json" || { echo "run_arm: $name wrote no result; see artifacts/bots/$name.out" >&2; exit 1; }
grep -E "Challenger won" artifacts/bots/$name.out | cut -c1-120
