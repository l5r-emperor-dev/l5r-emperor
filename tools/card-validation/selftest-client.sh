#!/usr/bin/env bash
# Issue #1530: prove a client detector of the card sweep on a commit that still has its known defect.
#   tools/card-validation/selftest-client.sh <commit> <card-id,card-id> <expected class_key prefix> <out-dir>
# Builds the current client harness (Main.CardSweepCapture.cs, the runner and the log scan) into a throwaway worktree at <commit>, plays the given cards, and passes when a
# client finding with that class_key is reported.
set -euo pipefail
commit=$1; cards=$2; expect=$3; out=$4
here=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
wt=$(mktemp -d "${TMPDIR:-/tmp}/cv-selftest-client-XXXX")
trap 'git -C "$here" worktree remove --force "$wt" >/dev/null 2>&1 || true' EXIT
git -C "$here" worktree add -q --detach "$wt" "$commit"
ln -s "$(readlink "$here/.tools" 2>/dev/null || echo "$here/.tools")" "$wt/.tools"
cp "$here/src/L5R.Client/Main.CardSweepCapture.cs" "$wt/src/L5R.Client/"
mkdir -p "$wt/tools/card-validation"; cp "$here"/tools/card-validation/run-client.sh "$here"/tools/card-validation/scan-client-logs.py "$wt/tools/card-validation/"
python3 - "$wt/src/L5R.Client/Main.ReactionFlowCapture.cs" <<'P'
import sys; p=sys.argv[1]; s=open(p).read()
anchor='            var forestReview = _captureMode.Contains("review") && _captureMode.Contains("forest");'
line='\n            if (_captureMode.Contains("cardsweep")) { await CaptureCardSweep(seat); return; }'
if 'CaptureCardSweep' not in s: s=s.replace(anchor, anchor+line, 1)
open(p,'w').write(s)
P
rm -rf "$out"; mkdir -p "$out"
L5R_CARD_SWEEP_CARDS="$cards" bash "$wt/tools/card-validation/run-client.sh" "$out" 0 1280x800 > "$out/selftest.log" 2>&1 || true
if grep -q "\"class_key\": *\"$expect" "$out/findings-client.jsonl" 2>/dev/null; then echo "SELFTEST_DETECTED $commit $expect"; else echo "SELFTEST_MISSED $commit $expect"; tail -5 "$out/selftest.log"; exit 1; fi
