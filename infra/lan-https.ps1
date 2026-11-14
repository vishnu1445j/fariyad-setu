<#
.SYNOPSIS
  HTTPS for the citizen app on the laptop's Wi-Fi address, with no internet: a mkcert certificate.
.DESCRIPTION
  The phone's microphone and the app's offline mode only work over HTTPS. When there is no
  internet for infra\tunnel.ps1, this makes a certificate for the laptop's LAN IP address,
  signed by a private certificate authority that mkcert creates on this laptop. The phone
  trusts it once that authority's certificate is installed on the phone (steps printed at
  the end, and in docs\phone-access.md).

  Run it once (and again if the laptop's IP address changes), then start the app with:
    powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1 -LanHttps
  and open https://<ip>:3000/citizen on the phone.

  Files go to infra\certs\ (git-ignored):
    lan.pem, lan-key.pem         the laptop's certificate and key (never copy the key anywhere)
    rootCA-for-phone.crt         the authority's PUBLIC certificate - this is what goes on the phone
    lan-host.txt                 the IP address the certificate is for
.PARAMETER Ip
  The laptop's Wi-Fi IPv4 address. Found automatically if left out.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\infra\lan-https.ps1
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\infra\lan-https.ps1 -Ip 192.168.1.23
#>
[CmdletBinding()]
param([string]$Ip)

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\_lib.ps1"
$root = Get-RepoRoot

# ---------------------------------------------------------------- mkcert
$mkcert = (Get-Command mkcert -ErrorAction SilentlyContinue).Source
if (-not $mkcert) {
    $mkcert = @("$env:LOCALAPPDATA\Microsoft\WinGet\Links\mkcert.exe", "$env:ProgramData\chocolatey\bin\mkcert.exe") |
              Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $mkcert) {
    Write-Err "mkcert is not installed."
    Write-Host "  Install it once (free, open source):"
    Write-Host "    winget install --id FiloSottile.mkcert"
    Write-Host "  then open a NEW terminal and run this script again."
    exit 1
}

# ---------------------------------------------------------------- the laptop's LAN address
if (-not $Ip) {
    $candidates = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
        Where-Object { $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" -and $_.PrefixOrigin -in @("Dhcp", "Manual") } |
        Sort-Object @{ Expression = { if ($_.InterfaceAlias -match "Wi-?Fi|WLAN|Wireless") { 0 } else { 1 } } }, InterfaceMetric
    $Ip = ($candidates | Select-Object -First 1).IPAddress
    if (-not $Ip) {
        Write-Err "Could not find this laptop's Wi-Fi address. Connect to the Wi-Fi, or pass -Ip 192.168.x.y"
        exit 1
    }
    if (@($candidates).Count -gt 1) {
        Write-Warn ("Several addresses found: " + (($candidates | ForEach-Object { "$($_.IPAddress) ($($_.InterfaceAlias))" }) -join ", ") + ". Using $Ip; pass -Ip to choose another.")
    }
}
Write-Step "Making a certificate for $Ip"

# ---------------------------------------------------------------- the certificate authority
# "mkcert -install" adds mkcert's private authority to THIS laptop's trusted certificates, so
# the laptop's own browser trusts https://<ip>:3000 too. Windows asks for confirmation.
Write-Step "Installing mkcert's local certificate authority on this laptop (Windows will ask you to confirm) ..."
& $mkcert -install
if ($LASTEXITCODE -ne 0) { Write-Err "mkcert -install failed."; exit 1 }

$certs = Join-Path $root "infra\certs"
New-Item -ItemType Directory -Force $certs | Out-Null

& $mkcert -key-file (Join-Path $certs "lan-key.pem") -cert-file (Join-Path $certs "lan.pem") $Ip localhost 127.0.0.1
if ($LASTEXITCODE -ne 0) { Write-Err "mkcert could not make the certificate."; exit 1 }
Set-Content -Path (Join-Path $certs "lan-host.txt") -Value $Ip -Encoding ascii

# The authority's PUBLIC certificate, renamed .crt so Android offers to install it.
# NEVER copy rootCA-key.pem from the same folder: whoever has it can impersonate any website
# to every device that trusts this authority.
$caRoot = (& $mkcert -CAROOT).Trim()
Copy-Item (Join-Path $caRoot "rootCA.pem") (Join-Path $certs "rootCA-for-phone.crt") -Force

Write-Host ""
Write-Ok "Certificate ready for https://${Ip}:3000"
Write-Host ""
Write-Host "  1. Put this file on the phone (USB cable, or a pen drive):" -ForegroundColor White
Write-Host "       $certs\rootCA-for-phone.crt" -ForegroundColor Yellow
Write-Host "     Android: Settings > Security > More security settings > Encryption & credentials >"
Write-Host "              Install a certificate > CA certificate > choose the file."
Write-Host "     iPhone:  open the file, install the profile, then Settings > General > About >"
Write-Host "              Certificate Trust Settings > turn it on."
Write-Host ""
Write-Host "  2. Allow port 3000 through the Windows firewall on the Private network (run once, as Administrator):" -ForegroundColor White
Write-Host "       New-NetFirewallRule -DisplayName 'Fariyad Setu web (3000)' -Direction Inbound -Protocol TCP -LocalPort 3000 -Action Allow -Profile Private"
Write-Host ""
Write-Host "  3. Start the app on the Wi-Fi:" -ForegroundColor White
Write-Host "       powershell -ExecutionPolicy Bypass -File .\infra\stop-all.ps1"
Write-Host "       powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1 -LanHttps"
Write-Host ""
Write-Host "  4. On the phone (same Wi-Fi), open:" -ForegroundColor White
Write-Host "       https://${Ip}:3000/citizen" -ForegroundColor Yellow
Write-Host ""
Write-Host "  After the demo you can remove the authority from the phone in the same settings screen,"
Write-Host "  and from this laptop with:  mkcert -uninstall"
