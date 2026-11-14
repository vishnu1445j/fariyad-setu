<#
.SYNOPSIS
  Gives the phone an HTTPS address for the citizen app: a free Cloudflare quick tunnel.
.DESCRIPTION
  The phone's microphone and the app's offline mode only work over HTTPS (a "secure
  context"). http://<laptop-ip>:3000 is not secure, so the phone needs either this tunnel
  (needs internet) or infra\lan-https.ps1 (no internet needed). See docs\phone-access.md.

  Runs "cloudflared tunnel --url http://localhost:3000", waits for the random
  https://<words>.trycloudflare.com address, and prints it with the page to open on the phone.
  No Cloudflare account is needed and it costs nothing. The address changes every run.
  Leave this window open while the demo runs; Ctrl+C closes the tunnel.

  Only port 3000 (the web app) is exposed. The API and the AI service stay on this laptop;
  the phone reaches the API through the web app's own proxy.
.PARAMETER Protocol
  How cloudflared talks to Cloudflare: http2 (default - plain TCP, works on most Wi-Fi and
  phone hotspots), quic (UDP, faster but often blocked, and it dropped the tunnel mid-demo
  on 2026-11-14) or auto.
.PARAMETER SetPublicUrl
  Also write the tunnel address into PUBLIC_BASE_URL in infra\.env, so links in SMS
  (Step 8) point at it. Restart the API afterwards for it to take effect.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\infra\tunnel.ps1
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\infra\tunnel.ps1 -SetPublicUrl
#>
[CmdletBinding()]
param(
    [int]$Port = 3000,
    [ValidateSet("http2", "quic", "auto")]
    [string]$Protocol = "http2",
    [switch]$SetPublicUrl
)

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\_lib.ps1"
$root = Get-RepoRoot

# ---------------------------------------------------------------- cloudflared
$exe = (Get-Command cloudflared -ErrorAction SilentlyContinue).Source
if (-not $exe) {
    $exe = @(
        "${env:ProgramFiles(x86)}\cloudflared\cloudflared.exe",
        "$env:ProgramFiles\cloudflared\cloudflared.exe",
        "$env:LOCALAPPDATA\Microsoft\WinGet\Links\cloudflared.exe"
    ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $exe) {
    Write-Err "cloudflared is not installed."
    Write-Host "  Install it once (free, from Cloudflare):"
    Write-Host "    winget install --id Cloudflare.cloudflared"
    Write-Host "  then open a NEW terminal and run this script again."
    exit 1
}

# ---------------------------------------------------------------- the web app must be up
if (-not (Get-ListenerPid -Port $Port)) {
    Write-Err "Nothing is listening on port $Port. Start the app first:"
    Write-Host "    powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1"
    exit 1
}

# ---------------------------------------------------------------- start the tunnel
$log = Join-Path $env:TEMP "fariyad-setu-tunnel.log"
Remove-Item $log -ErrorAction SilentlyContinue
Write-Step "Opening a Cloudflare quick tunnel to http://localhost:$Port ..."

# cloudflared prints the address on stderr. --no-autoupdate: never replace itself mid-demo.
$proc = Start-Process -FilePath $exe `
    -ArgumentList @("tunnel", "--no-autoupdate", "--protocol", $Protocol, "--url", "http://localhost:$Port") `
    -RedirectStandardError $log -RedirectStandardOutput "$log.out" -NoNewWindow -PassThru

$url = $null
for ($i = 0; $i -lt 60 -and -not $url; $i++) {
    Start-Sleep -Milliseconds 500
    if ($proc.HasExited) { break }
    if (Test-Path $log) {
        $m = Select-String -Path $log -Pattern "https://[a-z0-9-]+\.trycloudflare\.com" -AllMatches -ErrorAction SilentlyContinue |
             Select-Object -First 1
        if ($m) { $url = $m.Matches[0].Value }
    }
}

if (-not $url) {
    Write-Err "No tunnel address after 30 seconds. Is the laptop online? Log: $log"
    if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    exit 1
}

Write-Host ""
Write-Ok "Tunnel is up."
Write-Host ""
Write-Host "  On the phone, open:" -ForegroundColor White
Write-Host "    $url/citizen" -ForegroundColor Yellow
Write-Host "  Public status page:  $url/status"
Write-Host "  Officer screens:     $url/login"
Write-Host ""
Write-Host "  Then in Chrome's menu: 'Add to Home screen' / 'Install app'."
Write-Host "  The address changes every time this script runs."
Write-Host ""

if ($SetPublicUrl) {
    $envFile = Join-Path $root "infra\.env"
    $lines = Get-Content $envFile
    $found = $false
    $lines = $lines | ForEach-Object {
        if ($_ -match '^\s*PUBLIC_BASE_URL\s*=') { $found = $true; "PUBLIC_BASE_URL=$url" } else { $_ }
    }
    if (-not $found) { $lines += "PUBLIC_BASE_URL=$url" }
    # No byte-order mark: PowerShell 5.1's "-Encoding utf8" writes one, and .env readers choke on it.
    [System.IO.File]::WriteAllLines($envFile, [string[]]$lines, (New-Object System.Text.UTF8Encoding $false))
    Write-Ok "PUBLIC_BASE_URL in infra\.env is now $url - restart the API for SMS links to use it."
}

Write-Host "Leave this window open. Ctrl+C closes the tunnel." -ForegroundColor Cyan
try {
    Wait-Process -Id $proc.Id
} finally {
    if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    Write-Host "Tunnel closed."
}
