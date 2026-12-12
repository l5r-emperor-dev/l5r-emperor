#!/usr/bin/env bash
# Issue #1530: prove an engine detector of the card sweep on a commit that still has its known defect.
#   tools/card-validation/selftest-engine.sh <commit> <card-id,card-id> <expected class_key prefix> <out-dir>
# Builds the current harness (tests/L5R.Core.Tests/CardSweep) into a throwaway worktree at <commit>, sweeps the given cards, and passes when a finding with that class_key is reported.
set -euo pipefail
commit=$1; cards=$2; expect=$3; out=$4
here=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
wt=$(mktemp -d "${TMPDIR:-/tmp}/cv-selftest-XXXX")
trap 'git -C "$here" worktree remove --force "$wt" >/dev/null 2>&1 || true' EXIT
git -C "$here" worktree add -q --detach "$wt" "$commit"
ln -s "$(readlink "$here/.tools" 2>/dev/null || echo "$here/.tools")" "$wt/.tools"
mkdir -p "$wt/tests/L5R.Core.Tests/CardSweep"
cp "$here/tests/L5R.Core.Tests/CardSweep/CardSweep.cs" "$wt/tests/L5R.Core.Tests/CardSweep/"
python3 - "$wt/tests/L5R.Core.Tests/Program.cs" <<'P'
import sys; p=sys.argv[1]; s=open(p).read()
hook='if (args.Length > 0 && args[0] == "--card-sweep") return CardSweep.Sweep(args[1..]);\n'
if hook not in s: s=s.replace('var runner = new TestRunner(args);', hook+'var runner = new TestRunner(args);',1)
open(p,'w').write(s)
P
dotnet build "$wt/tests/L5R.Core.Tests/L5R.Core.Tests.csproj" -c Release --nologo -v q > "$out.build.log" 2>&1 || { echo "SELFTEST_BUILD_FAILED $commit (see $out.build.log)"; exit 2; }
rm -rf "$out"; (cd "$wt" && dotnet tests/L5R.Core.Tests/bin/Release/net10.0/L5R.Core.Tests.dll --card-sweep --out "$out" --cards "$cards" > "$out.log" 2>&1)
if grep -q "\"class_key\":\"$expect" "$out/findings-engine.jsonl" 2>/dev/null; then echo "SELFTEST_DETECTED $commit $expect"; else echo "SELFTEST_MISSED $commit $expect"; exit 1; fi
