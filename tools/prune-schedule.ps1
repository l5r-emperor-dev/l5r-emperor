# Issue #1415: the Windows half of tools/prune-schedule.sh. Runs tools/prune.py --delete --quiet once a week (Sunday 03:30) through Task Scheduler, with the same safety rules as a
# manual run. Called by prune-schedule.sh on Windows (Git Bash); it can also be run directly:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools/prune-schedule.ps1 install -Python <python.exe>
#   ... uninstall | status
# On Windows prune.py cannot see which folders processes are working in, so it keeps every worktree whole (#1410): a scheduled run removes only the main checkout's old captures
# and logs, old per-game arena logs, art packs no longer pinned and installer archives. What it removed is appended to artifacts/prune/prune.log in the main checkout.
param(
    [Parameter(Position = 0)][ValidateSet('install', 'uninstall', 'status')][string]$Action = 'status',
    [string]$Python
)
$ErrorActionPreference = 'Stop'
$main = Split-Path -Parent $PSScriptRoot
$name = 'L5R Emperor prune'
$log = Join-Path $main 'artifacts\prune\prune.log'

function Get-PruneTask { Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue }

switch ($Action) {
    'install' {
        if (-not $Python) { throw 'Give the Python 3.12+ that runs the project tools: -Python <path to python.exe>.' }
        # pythonw.exe runs the same interpreter without a console window, so the weekly run never flashes one on the desktop; prune.py writes its own log.
        $pythonw = Join-Path (Split-Path -Parent $Python) 'pythonw.exe'
        if (-not (Test-Path $pythonw)) { throw "No pythonw.exe beside $Python." }
        & $Python -c 'import sys; sys.exit(sys.version_info < (3, 12))'
        if ($LASTEXITCODE -ne 0) { throw "$Python is older than Python 3.12." }
        New-Item -ItemType Directory -Force (Join-Path $main 'artifacts\prune') | Out-Null
        $taskAction = New-ScheduledTaskAction -Execute $pythonw -Argument "`"$(Join-Path $main 'tools\prune.py')`" --delete --quiet" -WorkingDirectory $main
        $trigger = New-ScheduledTaskTrigger -Weekly -DaysOfWeek Sunday -At '03:30'
        # A laptop is usually asleep at 03:30: like launchd, run as soon as possible after a missed start. Below-normal priority; never more than two hours.
        $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 2) -Priority 7 -MultipleInstances IgnoreNew
        # Runs as the signed-in user, only while signed in, so no password is stored.
        $principal = New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive -RunLevel Limited
        Register-ScheduledTask -TaskName $name -Action $taskAction -Trigger $trigger -Settings $settings -Principal $principal `
            -Description 'Weekly prune of what can be regenerated from the L5R Emperor worktrees (tools/prune.py --delete; issue #1415).' -Force | Out-Null
        "Installed: Task Scheduler task '$name' (weekly, Sunday 03:30; runs late if the PC was asleep)."
    }
    'uninstall' {
        if (Get-PruneTask) { Unregister-ScheduledTask -TaskName $name -Confirm:$false }
        'Uninstalled.'
    }
    'status' {
        if ($task = Get-PruneTask) {
            $info = $task | Get-ScheduledTaskInfo
            $last = if ($info.LastRunTime -and $info.LastRunTime.Year -gt 2000) { "$($info.LastRunTime) (result $($info.LastTaskResult))" } else { 'never' }
            "Installed: '$name', $($task.State). Next run $($info.NextRunTime); last run $last."
        } else { 'Not installed.' }
        if (Test-Path $log) { Get-Content $log -Tail 12 }
    }
}
