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
    $conns = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue
    foreach ($c in $conns) {
        $proc = Get-Process -Id $c.OwningProcess -ErrorAction SilentlyContinue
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

Write-Ok "Stopped $stopped process(es). PostgreSQL was left running."
