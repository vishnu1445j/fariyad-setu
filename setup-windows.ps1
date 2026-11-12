# Fariyad Setu - Windows setup script
# Installs everything the project needs (no Docker), skipping anything already installed. All tools are free.
# Run from an ADMIN PowerShell, inside the folder that holds this file:
#   powershell -ExecutionPolicy Bypass -File .\setup-windows.ps1

$ErrorActionPreference = "Continue"

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    (New-Object Security.Principal.WindowsPrincipal $id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}
if (-not (Test-Admin)) {
    Write-Host "Please run this script from PowerShell opened with 'Run as administrator'." -ForegroundColor Red
    exit 1
}
if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
    Write-Host "winget not found. Install 'App Installer' from the Microsoft Store, then run this again." -ForegroundColor Red
    exit 1
}

function Refresh-Path {
    $env:Path = [Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User")
}

# name, winget id, command used to check, check that must pass
$tools = @(
    @{ Name = "Git";             Id = "Git.Git";                Check = { (git --version) 2>$null } },
    @{ Name = ".NET 8 SDK";      Id = "Microsoft.DotNet.SDK.8"; Check = { (dotnet --list-sdks 2>$null) -match '^8\.' } },
    @{ Name = "Node.js LTS";     Id = "OpenJS.NodeJS.LTS";      Check = { $v = (node --version) 2>$null; $v -and ([int]($v.TrimStart('v').Split('.')[0]) -ge 20) } },
    @{ Name = "Python 3.12";     Id = "Python.Python.3.12";     Check = { $vs = @(); foreach ($c in @('3.13','3.12','3.11')) { $o = (py -$c --version) 2>$null; if ($o) { $vs += $o } }; $o = (python --version) 2>$null; if ($o) { $vs += $o }; ($vs -match 'Python 3\.(11|12|13)\.').Count -gt 0 } },
    @{ Name = "PostgreSQL 18";   Id = "PostgreSQL.PostgreSQL.18"; Interactive = $true; Check = { (Get-Service -Name "postgresql*" -ErrorAction SilentlyContinue) -ne $null } }
)

$results = @()
foreach ($t in $tools) {
    $ok = $false
    try { $ok = [bool](& $t.Check) } catch { $ok = $false }
    if ($ok) {
        Write-Host "[OK]      $($t.Name) already installed" -ForegroundColor Green
        $results += [pscustomobject]@{ Tool = $t.Name; Status = "already installed" }
        continue
    }
    Write-Host "[INSTALL] $($t.Name) ..." -ForegroundColor Yellow
    if ($t.Interactive) {
        Write-Host "          The PostgreSQL installer will open. Keep the defaults (port 5432)," -ForegroundColor Yellow
        Write-Host "          choose a password for the 'postgres' user and WRITE IT DOWN (it goes in infra\.env as POSTGRES_ADMIN_PASSWORD)." -ForegroundColor Yellow
        Write-Host "          Untick 'Stack Builder' at the end." -ForegroundColor Yellow
        winget install --id $t.Id -e --accept-source-agreements --accept-package-agreements --interactive
        if ($LASTEXITCODE -ne 0) {
            Write-Host "          winget could not install PostgreSQL. Download the Windows installer from https://www.postgresql.org/download/windows/" -ForegroundColor Red
        }
    } else {
        winget install --id $t.Id -e --accept-source-agreements --accept-package-agreements --silent
    }
    Refresh-Path
    $ok2 = $false
    try { $ok2 = [bool](& $t.Check) } catch { $ok2 = $false }
    $results += [pscustomobject]@{ Tool = $t.Name; Status = $(if ($ok2) { "installed" } else { "installed - check after restart" }) }
}

# Put psql on PATH for this user (the PostgreSQL installer does not do it).
# The install folder is wherever the person pointed the installer, so ask the service
# itself rather than assuming C:\Program Files.
$bin = $null
$svc = Get-CimInstance Win32_Service -Filter "Name LIKE 'postgresql%'" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($svc -and $svc.PathName -match '"?([^"]*\\bin)\\pg_ctl\.exe"?') {
    $bin = $Matches[1]
} else {
    $pgDir = Get-ChildItem "$env:ProgramFiles\PostgreSQL" -Directory -ErrorAction SilentlyContinue |
             Sort-Object Name -Descending | Select-Object -First 1
    if ($pgDir) { $bin = Join-Path $pgDir.FullName "bin" }
}
if ($bin -and (Test-Path (Join-Path $bin "psql.exe"))) {
    $userPath = [Environment]::GetEnvironmentVariable("Path", "User")
    if ($userPath -notlike "*$bin*") {
        [Environment]::SetEnvironmentVariable("Path", "$userPath;$bin", "User")
        $results += [pscustomobject]@{ Tool = "psql on PATH"; Status = "added ($bin)" }
    } else {
        $results += [pscustomobject]@{ Tool = "psql on PATH"; Status = "already set" }
    }
}

# Useful global tools
Refresh-Path
if (Get-Command dotnet -ErrorAction SilentlyContinue) {
    dotnet tool install --global dotnet-ef 2>$null | Out-Null
    $results += [pscustomobject]@{ Tool = "dotnet-ef (EF Core CLI)"; Status = "installed / updated" }
}

Write-Host ""
Write-Host "================ SUMMARY ================" -ForegroundColor Cyan
$results | Format-Table -AutoSize
Write-Host "Next:" -ForegroundColor Cyan
Write-Host " 1. Close this window and open a NEW terminal (so PATH updates apply)."
Write-Host " 2. Check: git --version ; dotnet --version ; node --version ; python --version ; psql --version"
Write-Host " 3. Optional, for opening the app on a phone over HTTPS later: winget install Cloudflare.cloudflared ; winget install FiloSottile.mkcert"
Write-Host "    Optional, for real SMS in the demo: a spare Android phone with a SIM (setup in docs/sms-gateway-setup.md, Step 8)."
Write-Host " 4. Open the project folder in the Claude desktop app (Code tab) and paste Step 0 from PROMPTS.md."
