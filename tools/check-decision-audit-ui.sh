#!/usr/bin/env bash
# Issue #1438: every distinct decision in the replay corpus, loaded from the deciding seat, must be answerable through on-screen controls (the Ring destination hang of #1434).
# L5R_DECISION_AUDIT_ONLY=<replay file name> audits one game.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
dotnet build src/L5R.Client/L5R.Client.csproj --disable-build-servers -p:UseSharedCompilation=false -m:1 --nologo
mkdir -p artifacts/checks/decision-audit
# The rarer decisions: the first position of each distinct decision the core tests reach (tests/L5R.Core.Tests/DecisionFixtures.cs).
rm -rf artifacts/checks/decision-fixtures
dotnet build tests/L5R.Core.Tests -c Release --nologo -v q
L5R_DECISION_FIXTURES="$L5R_PROJECT_ROOT/artifacts/checks/decision-fixtures" "$(find tests/L5R.Core.Tests/bin/Release -name 'L5R.Core.Tests.exe' -o -name 'L5R.Core.Tests' -type f | head -1)" > artifacts/checks/decision-audit/fixtures.log 2>&1 || true
export L5R_DECISION_FIXTURES="$L5R_PROJECT_ROOT/artifacts/checks/decision-fixtures"
"$GODOT" --headless --editor --path src/L5R.Client --import --quit > artifacts/checks/decision-audit/import.log 2>&1
L5R_CAPTURE_DEADLINE="${L5R_CAPTURE_DEADLINE:-5400}" "$GODOT" --path src/L5R.Client --resolution 1920x1080 -- --profile=decision-audit-check --capture="$L5R_PROJECT_ROOT/artifacts/checks/decision-audit/decision-audit.png" --capture-mode="published-decision-audit" > artifacts/checks/decision-audit/native.log 2>&1
rg "^DECISION_AUDIT[ _](F|a|P)" artifacts/checks/decision-audit/native.log || true
rg -q "DECISION_AUDIT_PASS" artifacts/checks/decision-audit/native.log
# Duel positions whose arena did not open after other positions' duels: each in a process of its own, where it opens as in play.
for fixture in $(rg -o "DECISION_AUDIT_ISOLATE (\S+)" -r '$1' artifacts/checks/decision-audit/native.log || true); do
  L5R_DECISION_AUDIT_FIXTURE="$fixture" L5R_CAPTURE_DEADLINE=900 "$GODOT" --path src/L5R.Client --resolution 1920x1080 -- --profile=decision-audit-check --capture="$L5R_PROJECT_ROOT/artifacts/checks/decision-audit/isolated.png" --capture-mode="published-decision-audit" > "artifacts/checks/decision-audit/isolated-$fixture.log" 2>&1 || true
  rg "^DECISION_AUDIT_PROGRESS" "artifacts/checks/decision-audit/isolated-$fixture.log" || true
  rg -q "DECISION_AUDIT_PASS" "artifacts/checks/decision-audit/isolated-$fixture.log" || { echo "DECISION_AUDIT isolated $fixture failed"; exit 1; }
done
if rg -q 'ERROR:|SCRIPT ERROR:|Unhandled exception' artifacts/checks/decision-audit/native.log; then cat artifacts/checks/decision-audit/native.log; exit 1; fi
