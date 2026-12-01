#!/usr/bin/env bash
# compare_arm.sh <baseline.json> <name> <rules>   issue #1394 (B2): one line for summary.txt. A failed arm is recorded as failed, never compared from a result file an earlier run left.
cd "$(dirname "$0")/../.."
base=$1; name=$2; rules=$3
if [ -f "artifacts/bots/$name.json" ]; then
  line=$(python3 tools/bots/compare_tournament.py --baseline "$base" --arm "artifacts/bots/$name.json" | grep "artifacts/bots/$name.json")
else
  line="$name FAILED: no result (see artifacts/bots/$name.out)"
fi
echo "$(date +%H:%M) [$rules] $line" | tee -a artifacts/bots/summary.txt
