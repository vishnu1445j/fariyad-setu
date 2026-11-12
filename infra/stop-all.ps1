<#
.SYNOPSIS
  Stops the services started by run-all.ps1.
.DESCRIPTION
  Kills the terminals recorded in infra\.run-pids.json (and their child processes),
  then, with -Force, anything still listening on 5080 / 8000 / 3000.
  PostgreSQL is a Windows service and is left running.
#>
[CmdletBinding()]
param([switch]$Force)

$ErrorActionPreference = "Continue"
. "$PSScriptRoot\_lib.ps1"

$pidFile = "$PSScriptRoot\.run-pids.json"
$stopped = 0

if (Test-Path $pidFile) {
    $entries = @(Get-Content $pidFile -Raw | ConvertFrom-Json)
    foreach ($e in $entries) {
        $proc = Get-Process -Id $e.pid -ErrorAction SilentlyContinue
        if (-not $proc) { continue }
        Write-Step "Stopping $($e.name) (PID $($e.pid)) ..."
        # The recorded PID is the terminal window; dotnet / uvicorn / node are its children.
        Get-CimInstance Win32_Process -Filter "ParentProcessId = $($e.pid)" -ErrorAction SilentlyContinue |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        Stop-Process -Id $e.pid -Force -ErrorAction SilentlyContinue
        $stopped++
    }
    Remove-Item $pidFile -ErrorAction SilentlyContinue
} else {
    Write-Warn "infra\.run-pids.json not found - falling back to the ports."
}

foreach ($port in @(5080, 8000, 3000)) {
    foreach ($listenerPid in (Get-ListenerPid -Port $port)) {
        $proc = Get-Process -Id $listenerPid -ErrorAction SilentlyContinue
        if (-not $proc) { continue }
        if (-not $Force) {
            Write-Warn "Port ${port} still held by $($proc.ProcessName) (PID $($proc.Id)). Re-run with -Force to kill it."
            continue
        }
        Write-Step "Killing $($proc.ProcessName) (PID $($proc.Id)) on port $port ..."
        Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
        $stopped++
    }
}

# Stop-Process returns immediately, but the port stays bound for a moment. Without this wait
# a restart can "succeed" against the OLD process while the new build quietly fails to bind.
$stillHeld = @()
foreach ($port in @(5080, 8000, 3000)) {
    $freed = $false
    foreach ($attempt in 1..10) {
        if (-not (Get-ListenerPid -Port $port)) { $freed = $true; break }
        Start-Sleep -Milliseconds 500
    }
    if (-not $freed) { $stillHeld += $port }
}

if ($stillHeld.Count -gt 0) {
    Write-Err ("Still in use after stopping: port(s) " + ($stillHeld -join ", ") +
               ". Re-run with -Force, or close the terminal window running that service.")
    Write-Ok "Stopped $stopped process(es). PostgreSQL was left running."
    exit 1
}

Write-Ok "Stopped $stopped process(es); ports 5080, 8000 and 3000 are free. PostgreSQL was left running."
