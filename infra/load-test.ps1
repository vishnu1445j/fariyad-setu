<#
.SYNOPSIS
  Load test: 200 complaints in a minute against the running API, then a demo reset.
.DESCRIPTION
  Runs infra\load_test.py (open loop: one complaint every 0.3 s, each through the full
  pipeline), which writes docs\load-test.md with p50 / p95 / p99. Then refreshes
  docs\metrics.md (ai\scripts\evaluate.py copies the load-test summary into it).

  The test files real complaints, so afterwards it calls POST /demo/reset to put the demo
  data back (DEMO_MODE only). Pass -NoReset to keep them, e.g. to look at the dashboard.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\infra\load-test.ps1
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\infra\load-test.ps1 -Count 50 -Seconds 20 -NoReset
#>
[CmdletBinding()]
param(
    [int]$Count = 200,
    [int]$Seconds = 60,
    [switch]$NoReset
)

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\_lib.ps1"
$root = Get-RepoRoot
$python = Join-Path $root "ai\.venv\Scripts\python.exe"

if (-not (Get-ListenerPid -Port 5080)) {
    Write-Err "The API is not running on port 5080. Start it with infra\run-all.ps1"
    exit 1
}

Write-Step "Filing $Count complaints over $Seconds s ..."
& $python (Join-Path $root "infra\load_test.py") --count $Count --seconds $Seconds
$testExit = $LASTEXITCODE

Write-Step "Refreshing docs\metrics.md ..."
Push-Location (Join-Path $root "ai")
try { & $python "scripts\evaluate.py" | Select-Object -Last 1 } finally { Pop-Location }

if (-not $NoReset) {
    Write-Step "Resetting the demo data (POST /demo/reset) ..."
    $login = Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5080/api/auth/login" -ContentType "application/json" `
        -Body '{"username":"DDO_BTD","password":"demo1234"}'
    $reset = Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:5080/demo/reset" -Headers @{ Authorization = "Bearer $($login.token)" } -TimeoutSec 120
    Write-Ok $reset.message
}

if ($testExit -ne 0) { Write-Err "Some complaints failed - see docs\load-test.md"; exit 1 }
Write-Ok "Done. Results in docs\load-test.md and docs\metrics.md."
