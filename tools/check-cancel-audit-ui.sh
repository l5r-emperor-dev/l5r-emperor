#!/usr/bin/env bash
# Issue #1422: opens every distinct action in the replay corpus as the sidebar does and requires Cancel at each step, a final Confirm, and a Cancel that leaves the match unchanged.
# About 9 minutes. L5R_CANCEL_AUDIT_ONLY=<replay file name> audits one game and saves a screenshot at each finding.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
l5r_require_godot
cd "$L5R_PROJECT_ROOT"
dotnet build src/L5R.Client/L5R.Client.csproj --disable-build-servers -p:UseSharedCompilation=false -m:1 --nologo
mkdir -p artifacts/checks/cancel-audit
"$GODOT" --headless --editor --path src/L5R.Client --import --quit > artifacts/checks/cancel-audit/import.log 2>&1
"$GODOT" --path src/L5R.Client --resolution 1920x1080 -- --profile=cancel-audit-check --capture="$L5R_PROJECT_ROOT/artifacts/checks/cancel-audit/cancel-audit.png" --capture-mode="published-cancel-audit" > artifacts/checks/cancel-audit/native.log 2>&1
rg "^CANCEL_AUDIT" artifacts/checks/cancel-audit/native.log || true
rg -q "CANCEL_AUDIT_PASS" artifacts/checks/cancel-audit/native.log
if rg -q 'ERROR:|SCRIPT ERROR:|Unhandled exception' artifacts/checks/cancel-audit/native.log; then cat artifacts/checks/cancel-audit/native.log; exit 1; fi
