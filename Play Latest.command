#!/bin/bash
# Launch the checked-out development version, including unmerged local UI work.
set -euo pipefail
l5r_checkout="$(cd "$(dirname "$0")" && pwd)"
mkdir -p "$l5r_checkout/artifacts/checks"
# Windows only (tools/run.sh): the command window shows the build and closes when the game starts. L5R_HIDE_CONSOLE=0 keeps it open.
export L5R_HIDE_CONSOLE="${L5R_HIDE_CONSOLE:-1}"
export L5R_LAUNCH_LOG="$l5r_checkout/artifacts/checks/latest-launch.log"
: > "$L5R_LAUNCH_LOG"
/bin/bash "$l5r_checkout/tools/run.sh" "$@" 2>&1 | tee -a "$L5R_LAUNCH_LOG"
