#!/usr/bin/env bash
# fallback_checks.sh <minutes> <jobs> name=rules ...   (issue #1811, skill rule-fallback-check)
# Runs the fallback check for several rule sets, one after another, so that each has the computer to itself. Writes artifacts/bots/fallback/<name>.txt (the report) and <name>.jsonl (every
# sample). A name whose report is finished is skipped, so the same command continues a run that was stopped. "name=none" compares Highlander with itself.
# <jobs> is the number of games the arena plays side by side on this computer: the search limit is in seconds, so other work on it changes the answer. On a Mac the computer is kept awake.
set -euo pipefail
cd "$(dirname "$0")/../.."
[ $# -ge 3 ] || { sed -n '2,5p' "$0" >&2; exit 2; }
minutes=$1; jobs=$2; shift 2; out=artifacts/bots/fallback; mkdir -p "$out"
for arm in "$@"; do case "$arm" in ?*=?*) ;; *) echo "fallback_checks: '$arm' is not name=rules" >&2; exit 2 ;; esac; done
if pgrep -f 'Runner\.Listener' > /dev/null 2>&1 && [ "${L5R_RF_WITH_RUNNER:-}" != 1 ]; then
  echo "fallback_checks: the GitHub Actions runner is on, and a CI job would change the timing. Stop it first (docs/SELF_HOSTED_RUNNER.md)." >&2; exit 3
fi
if command -v caffeinate > /dev/null 2>&1; then caffeinate -i -w $$ & fi
# shellcheck source=/dev/null
source tools/env.sh
dll=tests/L5R.AI.Tests/bin/Release/net10.0/L5R.AI.Tests.dll
dotnet build -c Release tests/L5R.AI.Tests > "$out/build.log" 2>&1 || { tail -5 "$out/build.log" >&2; exit 1; }
running=; trap '[ -z "$running" ] || kill "$running" 2> /dev/null || true' EXIT
trap 'exit 130' INT TERM
failed=0
for arm in "$@"; do
  name=${arm%%=*}; rules=${arm#*=}
  if grep -q 'RESULT:' "$out/$name.txt" 2> /dev/null; then echo "$name: already done"; continue; fi
  rm -f "$out/$name.txt" "$out/$name.jsonl"
  { echo "# $name: $rules"; echo "# commit $(git rev-parse HEAD), $(uname -sm), $minutes minutes, $jobs side by side"; echo "# started $(date -u +%Y-%m-%dT%H:%MZ), load $(uptime 2> /dev/null | sed 's/.*averages*: *//' || true)"; } > "$out/$name.part"
  echo "$name: started $(date +%H:%M)"
  L5R_RF_RULES="$rules" L5R_RF_MINUTES="$minutes" L5R_RF_JOBS="$jobs" L5R_RF_OUT="$out/$name.jsonl" dotnet "$dll" --filter rule-fallback-run >> "$out/$name.part" 2>&1 & running=$!
  wait "$running" || true; running=
  echo "# ended $(date -u +%Y-%m-%dT%H:%MZ), load $(uptime 2> /dev/null | sed 's/.*averages*: *//' || true)" >> "$out/$name.part"
  mv "$out/$name.part" "$out/$name.txt"
  grep 'RESULT:' "$out/$name.txt" || { echo "$name: NO RESULT, see $out/$name.txt" >&2; failed=1; }
done
exit $failed
