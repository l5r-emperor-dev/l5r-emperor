#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/env.sh"
cd "$L5R_PROJECT_ROOT"
export MSBUILDDISABLENODEREUSE=1
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
if ! command -v dotnet >/dev/null || [ "$(dotnet --version)" != "10.0.400" ]; then
  echo 'Install the pinned SDK first: python tools/bootstrap.py --install' >&2
  exit 1
fi
# --part runs one slice of the rules checks so CI can run them as parallel jobs (issue #798): py | registration | small | quick | core | ai.
# core and ai take --shard I/N (their console runners split the selected cases into N deterministic slices) and, with it, --split K
# (issue #1458): the job's slice is run as K finer slices side by side, shards (I-1)*K+1 .. I*K of N*K, so a job on a runner with
# idle cores uses them. Over I = 1..N those are exactly the shards 1..N*K, each once.
usage='Usage: bash tools/check.sh [--skip-client | --client-only | --part py|registration|small|quick | --part core|ai [--shard I/N [--split K]]]'
part=''
shard=()
shard_spec=''
split=1
case "${1:-}" in
  ''|--skip-client|--client-only) ;;
  --part)
    part="${2:-}"
    case "$part" in py|registration|small|quick|core|ai) ;; *) part='bad' ;; esac
    if [ "$#" -ge 2 ]; then shift 2; else shift "$#"; fi
    while [ "$#" -gt 0 ] && [ "$part" != bad ]; do
      case "$1" in
        --shard) if [ -n "${2:-}" ] && [ -z "$shard_spec" ]; then shard_spec="$2"; shift 2; else part='bad'; fi ;;
        --split) if [ -n "${2:-}" ]; then split="$2"; shift 2; else part='bad'; fi ;;
        *) part='bad' ;;
      esac
    done
    if [ -n "$shard_spec" ] && [ "$part" != core ] && [ "$part" != ai ]; then part='bad'; fi
    case "$split" in ''|*[!0-9]*|0) part='bad' ;; esac
    if [ "$split" != 1 ]; then case "$shard_spec" in [1-9]*/[1-9]*) ;; *) part='bad' ;; esac; fi
    if [ "$part" = bad ]; then echo "$usage" >&2; exit 2; fi
    if [ -n "$shard_spec" ]; then shard=(--shard "$shard_spec"); fi ;;
  *)
    echo "$usage" >&2
    exit 2 ;;
esac
l5r_python="${L5R_PYTHON:-python3}"
if ! command -v "$l5r_python" >/dev/null; then l5r_python=python; fi
run_lint() {
  # Fast, always-run comment-swallow lint (issue #498's shape: new code appended
  # after an existing trailing // lands inside the comment and silently never
  # runs). Scoped to lines this branch changed, not the whole repository.
  "$l5r_python" tools/lint_comment_swallow.py
}
run_python_tests() {
  "$l5r_python" -m unittest discover -s tools/collaboration -p 'test_*.py'
  "$l5r_python" -m unittest discover -s tools/content -p 'test_*.py'
  "$l5r_python" -m unittest discover -s tools/hooks -p 'test_*.py'
  "$l5r_python" -m unittest discover -s tools/quality -p 'test_*.py'
  "$l5r_python" -m unittest discover -s tools -p 'test_meshy.py'
  "$l5r_python" -m unittest discover -s tools -p 'test_bootstrap.py'
  "$l5r_python" -m unittest discover -s tools -p 'test_lint_comment_swallow.py'
  "$l5r_python" -m unittest discover -s tools -p 'test_prune.py' # issue #1394: the pruning tool's safety rules
}
build_dotnet_project() {
  dotnet build "tests/$1/$1.csproj" --disable-build-servers -p:UseSharedCompilation=false -m:1 --nologo
}
# test_dotnet_project NAME [runner args...]: run one built console test project's dll.
test_dotnet_project() {
  local project="$1"; shift
  dotnet "tests/$project/bin/Debug/net10.0/$project.dll" "$@"
}
# run_dotnet_project NAME [runner args...]: build one console test project, then run its dll.
run_dotnet_project() {
  build_dotnet_project "$1"
  test_dotnet_project "$@"
}
test_small_projects() {
  for project in L5R.Server.Tests L5R.Client.Transport.Tests L5R.Client.Collection.Tests; do test_dotnet_project "$project"; done
}
build_client() {
  if [ ! -x "$GODOT" ]; then
    echo 'Install the pinned Godot .NET editor: python tools/bootstrap.py --install' >&2
    exit 1
  fi
  dotnet build src/L5R.Client/L5R.Client.csproj --disable-build-servers -p:UseSharedCompilation=false -m:1 --nologo
}
# Godot import and smoke run of the built client; Godot can log an error and still exit 0, so the logs decide.
test_client() {
  "$GODOT" --headless --editor --path "$L5R_PROJECT_ROOT/src/L5R.Client" --log-file "$L5R_PROJECT_ROOT/artifacts/checks/import.log" --import
  "$GODOT" --headless --path "$L5R_PROJECT_ROOT/src/L5R.Client" --log-file "$L5R_PROJECT_ROOT/artifacts/checks/smoke.log" --quit-after 3
  if grep -Eq '(ERROR:|SCRIPT ERROR:)' artifacts/checks/import.log artifacts/checks/smoke.log; then
    echo 'Godot reported an error; inspect artifacts/checks/*.log.' >&2
    exit 1
  fi
}
# start_stage NAME COMMAND...: run one stage of a full run in the background, its output in artifacts/checks/stage-NAME.log.
# The inner subshell restores set -e (a function that stops at its first failing command), which `|| status=$?` would switch off.
stage_names=()
stage_pids=()
# Issue #1394 (T3): stopping a full run (Ctrl-C, a closed terminal, a CI cancel) stops every stage it started and their children, instead of leaving up to
# eight test processes running. Only this run's own process tree is touched.
# A process that treats TERM as a request for a graceful shutdown (an ASP.NET host in the server tests) gets two seconds, then KILL.
# Issue #1409: Git Bash on Windows has no pgrep; its ps -ef lists every child (native dotnet and Godot processes too) with its parent, so the tree is found either way.
children() { pgrep -P "$1" 2>/dev/null || ps -ef 2>/dev/null | awk -v p="$1" 'NR > 1 && $3 == p { print $2 }'; }
check_tree() { local p; for p in $(children "$1"); do check_tree "$p"; done; echo "$1"; }
check_stop() {
  trap - INT TERM HUP
  [ "${#stage_pids[@]}" -gt 0 ] || return 0 # stopped during the build: no stage has started (and Bash 3.2 rejects an empty array under set -u)
  local pids=() p
  for p in "${stage_pids[@]}"; do pids+=($(check_tree "$p")); done
  [ "${#pids[@]}" -eq 0 ] && return
  kill "${pids[@]}" 2>/dev/null || true
  sleep 2
  kill -9 "${pids[@]}" 2>/dev/null || true
}
trap 'check_stop; exit 130' INT
trap 'check_stop; exit 143' TERM
trap 'check_stop; exit 129' HUP
start_stage() {
  local name="$1"; shift
  (
    set +e
    SECONDS=0
    ( set -e; "$@" )
    status=$?
    echo "Stage '$name' exited $status after ${SECONDS}s."
    exit "$status"
  ) > "artifacts/checks/stage-$name.log" 2>&1 &
  stage_names+=("$name")
  stage_pids+=("$!")
}
# run_shards PROJECT: build it, then run this job's slice: one process, or with --split K, K finer slices side by side. Each line of a
# split run is printed as it comes with its shard in front (the last RUN line of a shard is still the case that hung in a timed-out log).
run_shards() {
  build_dotnet_project "$1"
  if [ "$split" = 1 ]; then test_dotnet_project "$1" ${shard[@]+"${shard[@]}"}; return; fi
  local shard_i="${shard_spec%%/*}" shard_n="${shard_spec##*/}" j sub status=0
  for ((j = 1; j <= split; j++)); do
    sub="$(( (shard_i - 1) * split + j ))/$(( shard_n * split ))"
    ( set -o pipefail; test_dotnet_project "$1" --shard "$sub" 2>&1 | awk -v p="[$sub] " '{ print p $0; fflush() }' ) &
    stage_pids+=("$!") # an interrupted run stops these too (check_stop)
  done
  for j in "${stage_pids[@]}"; do wait "$j" || status=1; done
  return "$status"
}
if [ -n "$part" ]; then
  case "$part" in
    py) L5R_SKIP_REGISTRATION_BUILD=1 run_python_tests ;;
    registration)
      # The two scratch-repo builds are independent and each ~100 s: run them side by side, fail if either fails.
      "$l5r_python" -m unittest discover -s tools/content -p 'test_parallel_wave_registration.py' &
      wave_pid=$!
      "$l5r_python" -m unittest discover -s tools/content -p 'test_parallel_mechanism_registration.py' &
      mechanism_pid=$!
      registration_status=0
      wait "$wave_pid" || registration_status=1
      wait "$mechanism_pid" || registration_status=1
      [ "$registration_status" -eq 0 ] || exit 1 ;;
    core) run_shards L5R.Core.Tests ;;
    ai) run_shards L5R.AI.Tests ;;
    small)
      run_lint
      for project in L5R.Server.Tests L5R.Client.Transport.Tests L5R.Client.Collection.Tests; do run_dotnet_project "$project"; done ;;
    # quick = py + small, one CI job: both are short, so a job each would mostly pay for checkout.
    quick)
      L5R_SKIP_REGISTRATION_BUILD=1 run_python_tests
      run_lint
      for project in L5R.Server.Tests L5R.Client.Transport.Tests L5R.Client.Collection.Tests; do run_dotnet_project "$project"; done ;;
  esac
  echo "Part '$part' passed."
  exit 0
fi
run_lint
mkdir -p artifacts/checks
# --client-only runs just the native client build, Godot import and smoke run (CI runs it beside the rules checks, in parallel).
if [ "${1:-}" = "--client-only" ]; then
  build_client
  test_client
  echo 'All requested checks passed.'
  exit 0
fi
# A full run (no argument, --skip-client) builds everything once, then runs its stages side by side (issue #805): one after
# another they took ~12 min on the Mac CI runner, which takes one job at a time, so more matrix jobs would only queue there.
# Core and AI run as L5R_CHECK_SHARDS slices each (default 3), the same exact partitions the Windows jobs use.
shards="${L5R_CHECK_SHARDS:-3}"
case "$shards" in ''|*[!0-9]*|0) echo 'L5R_CHECK_SHARDS must be a positive whole number.' >&2; exit 2 ;; esac
for project in L5R.Core.Tests L5R.AI.Tests L5R.Server.Tests L5R.Client.Transport.Tests L5R.Client.Collection.Tests; do
  build_dotnet_project "$project"
done
if [ "${1:-}" != "--skip-client" ]; then build_client; fi
rm -f artifacts/checks/stage-*.log
start_stage python run_python_tests
start_stage small test_small_projects
for ((i = 1; i <= shards; i++)); do
  start_stage "core-$i" test_dotnet_project L5R.Core.Tests --shard "$i/$shards"
  start_stage "ai-$i" test_dotnet_project L5R.AI.Tests --shard "$i/$shards"
done
if [ "${1:-}" != "--skip-client" ]; then start_stage client test_client; fi
# Print each stage's log whole, in start order, once it ends: a passing stage folds into a group on GitHub, a failing one stays open.
failed_stages=()
for i in "${!stage_pids[@]}"; do
  name="${stage_names[$i]}"
  status=0
  wait "${stage_pids[$i]}" || status=$?
  if [ "$status" -eq 0 ] && [ -n "${GITHUB_ACTIONS:-}" ]; then echo "::group::Stage $name"; else echo "=== Stage $name ==="; fi
  cat "artifacts/checks/stage-$name.log"
  if [ "$status" -eq 0 ] && [ -n "${GITHUB_ACTIONS:-}" ]; then echo '::endgroup::'; fi
  if [ "$status" -ne 0 ]; then failed_stages+=("$name"); fi
done
if [ "${#failed_stages[@]}" -gt 0 ]; then
  echo "Failed stages: ${failed_stages[*]} (logs: artifacts/checks/stage-NAME.log)." >&2
  exit 1
fi
echo 'All requested checks passed.'
