<#
.SYNOPSIS
  Starts every Fariyad Setu service in its own terminal window.
.DESCRIPTION
  Checks PostgreSQL first, then starts whichever services already exist:
    api  - ASP.NET Core  http://localhost:5080   (Step 2)
    ai   - FastAPI       http://localhost:8000   (Step 4)
    web  - Next.js       http://localhost:3000   (Step 5)
  Services not built yet are skipped with a note, so this script is usable from Step 1 onwards.
  PIDs are written to infra\.run-pids.json for stop-all.ps1.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1
  powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1 -Only api,ai
  powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1 -Prod
    (web as a production build - use this with infra\tunnel.ps1: the development build's
     scripts are ~10 MB and take minutes to reach a phone through the tunnel)
  powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1 -LanHttps
    (web over HTTPS on the Wi-Fi, for a phone with no internet - run infra\lan-https.ps1 once
     first; see docs\phone-access.md)
#>
[CmdletBinding()]
param(
    # No ValidateSet: run through "powershell -File", "-Only api,ai" arrives as ONE string,
    # which a ValidateSet rejects. It is split on commas below and checked by hand instead.
    [string[]]$Only = @("api", "ai", "web"),

    # Serve the web app over HTTPS on all interfaces with the mkcert certificate made by
    # infra\lan-https.ps1, so a phone on the same Wi-Fi gets the microphone (secure context).
    [switch]$LanHttps,

    # Build the web app and serve the production build (next build + next start) instead of
    # the development server. Minified scripts are ~20x smaller, which is what makes the
    # Cloudflare tunnel usable from a phone. A code change then needs a restart to show up.
    [switch]$Prod
)

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\_lib.ps1"

$Only = @($Only | ForEach-Object { $_ -split "," } | ForEach-Object { $_.Trim().ToLowerInvariant() } | Where-Object { $_ })
$unknown = @($Only | Where-Object { $_ -notin @("api", "ai", "web") })
if ($unknown.Count -gt 0) {
    Write-Err ("Unknown service(s): " + ($unknown -join ", ") + ". Use api, ai and/or web, e.g. -Only api,ai")
    exit 1
}

$root    = Get-RepoRoot
$envVars = Read-DotEnv
$dbHost  = Get-EnvValue $envVars "DB_HOST" "localhost"
$dbPort  = [int](Get-EnvValue $envVars "DB_PORT" "5432")

Write-Step "Checking PostgreSQL on ${dbHost}:${dbPort} ..."
if (-not (Test-PostgresReachable -DbHost $dbHost -Port $dbPort)) {
    Write-Err ("PostgreSQL is not reachable. Try:  Start-Service " + (Get-PostgresServiceName))
    Write-Host "       Not installed yet? Run setup-windows.ps1 from an admin PowerShell, then infra\db-setup.ps1." -ForegroundColor Gray
    exit 1
}
Write-Ok "PostgreSQL is up."

# name, folder, port, the step that creates it, a check that it exists, how to start it
$webCommand = "if (-not (Test-Path node_modules)) { npm install }; npm run dev"
if ($LanHttps) {
    $cert = Join-Path $root "infra\certs\lan.pem"
    $key = Join-Path $root "infra\certs\lan-key.pem"
    if (-not ((Test-Path $cert) -and (Test-Path $key))) {
        Write-Err "No LAN certificate yet. Run: powershell -ExecutionPolicy Bypass -File .\infra\lan-https.ps1"
        exit 1
    }
    $lanHost = (Get-Content (Join-Path $root "infra\certs\lan-host.txt") -ErrorAction SilentlyContinue | Select-Object -First 1)
    # -H 0.0.0.0: listen on the Wi-Fi, not only on localhost. Only port 3000 is exposed; the
    # API (5080) and AI (8000) stay on this laptop and are reached through Next's proxy.
    $webCommand = "if (-not (Test-Path node_modules)) { npm install }; `$env:FS_LAN_HOST = '$lanHost'; npx next dev -H 0.0.0.0 --experimental-https --experimental-https-key '$key' --experimental-https-cert '$cert'"
}

if ($Prod -and $LanHttps) {
    Write-Err "-Prod and -LanHttps cannot be combined (next start has no HTTPS option). On the LAN the development server is fast enough."
    exit 1
}
if ($Prod) {
    $webCommand = "if (-not (Test-Path node_modules)) { npm install }; npm run build; if (`$LASTEXITCODE -eq 0) { npm run start -- -p 3000 } else { Write-Host 'BUILD FAILED - see above' -ForegroundColor Red }"
}

$services = @(
    @{ Name = "api"; Dir = "$root\api"; Port = 5080; Step = "Step 2";
       Marker = { Test-Path "$root\api\FariyadSetu.Api\FariyadSetu.Api.csproj" };
       # --project is required: the api folder holds a solution with two projects.
       Command = "dotnet run --project FariyadSetu.Api --no-launch-profile --urls http://localhost:5080" },
    @{ Name = "ai"; Dir = "$root\ai"; Port = 8000; Step = "Step 4";
       Marker = { if (Test-Path "$root\ai\app\main.py") { $true } else { $null } };
       # The venv's own python, so nothing depends on activation or on which python is on PATH.
       # 127.0.0.1 only: the AI service is internal and must not be reachable from the Wi-Fi.
       Command = ".\.venv\Scripts\python.exe -m uvicorn app.main:app --host 127.0.0.1 --port 8000" },
    @{ Name = "web"; Dir = "$root\web"; Port = 3000; Step = "Step 5";
       Marker = { if (Test-Path "$root\web\package.json") { $true } else { $null } };
       # First run on a fresh clone: install the packages, then start.
       Command = $webCommand }
)

$started = @()
foreach ($s in $services) {
    if ($Only -notcontains $s.Name) { continue }

    $exists = $false
    try { $exists = [bool](& $s.Marker) } catch { $exists = $false }
    if (-not $exists) {
        Write-Warn "$($s.Name): not built yet - comes in $($s.Step). Skipped."
        continue
    }

    $busy = Get-NetTCPConnection -LocalPort $s.Port -State Listen -ErrorAction SilentlyContinue
    if ($busy) {
        Write-Warn "$($s.Name): port $($s.Port) is already in use (PID $($busy[0].OwningProcess)). Skipped."
        continue
    }

    Write-Step "Starting $($s.Name) on port $($s.Port) ..."
    $title = "fariyad-" + $s.Name
    $inner = "Set-Location '" + $s.Dir + "'; " + $s.Command
    $p = Start-Process -FilePath "powershell.exe" -PassThru -ArgumentList @("-NoExit", "-ExecutionPolicy", "Bypass", "-Command", $inner)
    $started += [pscustomobject]@{ name = $s.Name; pid = $p.Id; port = $s.Port; title = $title }
    Write-Ok "$($s.Name) started (PID $($p.Id)) -> http://localhost:$($s.Port)"
}

if ($started.Count -gt 0) {
    # Add to the record rather than replace it: "-Only api" must not make stop-all forget the
    # ai and web windows an earlier run started. Entries whose process has gone are dropped.
    $pidFile = "$PSScriptRoot\.run-pids.json"
    $known = Read-RunPids -Path $pidFile
    $startedNames = @($started | ForEach-Object { $_.name })
    $kept = @($known | Where-Object {
        $_.name -notin $startedNames -and (Get-Process -Id $_.pid -ErrorAction SilentlyContinue)
    })
    @($kept + $started) | ConvertTo-Json -Depth 3 | Set-Content -Path $pidFile -Encoding UTF8
    Write-Host ""
    Write-Host "Stop everything with:  powershell -ExecutionPolicy Bypass -File .\infra\stop-all.ps1" -ForegroundColor Gray
} else {
    Write-Warn "Nothing was started."
}
