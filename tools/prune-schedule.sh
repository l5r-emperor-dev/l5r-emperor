#!/usr/bin/env bash
# Issue #1394 (P1): runs tools/prune.py --delete once a week (Sunday 03:30) through launchd on a Mac (Task Scheduler on Windows), with the same safety rules as a manual run.
#   bash tools/prune-schedule.sh install     writes and loads ~/Library/LaunchAgents/dev.l5r-emperor.prune.plist
#   bash tools/prune-schedule.sh uninstall   unloads and removes it
#   bash tools/prune-schedule.sh status      shows whether it is loaded and the last lines of its log
# Each run appends what it removed to artifacts/prune/prune.log in the main checkout and its output to artifacts/prune/launchd.log. A run does nothing when origin/main cannot
# be fetched. Install it only after reviewing a dry run: python3 tools/prune.py
# On Windows (Git Bash) the same three commands install a Task Scheduler task instead, through tools/prune-schedule.ps1 (issue #1415).
set -euo pipefail
main="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*)
    python=""
    for candidate in "${L5R_PYTHON:-}" python3 python; do
      [ -n "$candidate" ] && command -v "$candidate" >/dev/null && "$candidate" -c 'import sys; sys.exit(sys.version_info < (3, 12))' 2>/dev/null && { python="$("$candidate" -c 'import sys; print(sys.executable)')"; break; }
    done
    [ -n "$python" ] || [ "${1:-status}" != install ] || { echo "Python 3.12 or newer is required; set L5R_PYTHON to its python.exe." >&2; exit 1; }
    exec powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$main/tools/prune-schedule.ps1")" "${1:-status}" ${python:+-Python "$python"} ;;
esac
label=dev.l5r-emperor.prune
plist="$HOME/Library/LaunchAgents/$label.plist"
case "${1:-status}" in
  install)
    mkdir -p "$HOME/Library/LaunchAgents" "$main/artifacts/prune"
    cat > "$plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$label</string>
  <key>ProgramArguments</key><array><string>/usr/bin/python3</string><string>$main/tools/prune.py</string><string>--delete</string><string>--quiet</string></array>
  <key>WorkingDirectory</key><string>$main</string>
  <key>StartCalendarInterval</key><dict><key>Weekday</key><integer>0</integer><key>Hour</key><integer>3</integer><key>Minute</key><integer>30</integer></dict>
  <key>StandardOutPath</key><string>$main/artifacts/prune/launchd.log</string>
  <key>StandardErrorPath</key><string>$main/artifacts/prune/launchd.log</string>
  <key>LowPriorityIO</key><true/>
  <key>Nice</key><integer>10</integer>
</dict>
</plist>
PLIST
    launchctl unload "$plist" 2>/dev/null || true
    launchctl load "$plist"
    echo "Installed: $plist (weekly, Sunday 03:30)" ;;
  uninstall)
    launchctl unload "$plist" 2>/dev/null || true
    rm -f "$plist"
    echo "Uninstalled." ;;
  status)
    # `launchctl list <label>` rather than a pipe into grep -q: under pipefail, grep exiting early made launchctl die of SIGPIPE and a loaded job read as "Not installed"
    if launchctl list "$label" >/dev/null 2>&1; then echo "Loaded: $plist"; else echo "Not installed."; fi
    tail -n 12 "$main/artifacts/prune/launchd.log" 2>/dev/null || true ;;
  *) echo "Usage: bash tools/prune-schedule.sh install|uninstall|status" >&2; exit 2 ;;
esac
