<#
.SYNOPSIS
  Generates the VAPID key pair for Web Push and writes it into infra\.env.
.DESCRIPTION
  Web Push (Step 8) is free and needs no account: the API signs each push with a key pair of
  our own (VAPID, RFC 8292) and the browser's push service checks the signature. This makes
  that pair - an ECDSA P-256 key - with Windows' own crypto, no extra tools.

  Fills VAPID_PUBLIC_KEY and VAPID_PRIVATE_KEY in infra\.env when they are empty. It never
  replaces existing keys unless you pass -Force: new keys silently break every phone that
  already subscribed (they must subscribe again). Restart the API afterwards.

  The private key stays in infra\.env, which is git-ignored. Never commit or share it.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\infra\gen-vapid.ps1
#>
[CmdletBinding()]
param([switch]$Force)

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\_lib.ps1"
$root = Get-RepoRoot
$envFile = Join-Path $root "infra\.env"

if (-not (Test-Path $envFile)) {
    Write-Err "infra\.env not found. Run infra\gen-secrets.ps1 first."
    exit 1
}

$existingPublic = Get-EnvValue -Env (Read-DotEnv -Path $envFile) -Key "VAPID_PUBLIC_KEY"
if ($existingPublic -and -not $Force) {
    Write-Ok "VAPID keys are already set in infra\.env - nothing changed."
    Write-Host "  (Pass -Force to replace them. Every subscribed phone would then have to subscribe again.)"
    exit 0
}

function ConvertTo-Base64Url([byte[]]$bytes) {
    [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

# P-256 key pair. Public key = uncompressed point 0x04 || X || Y (65 bytes); private = D (32 bytes).
$ecdsa = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
$p = $ecdsa.ExportParameters($true)
$public = ConvertTo-Base64Url ([byte[]](@(4) + $p.Q.X + $p.Q.Y))
$private = ConvertTo-Base64Url $p.D
$ecdsa.Dispose()

if ($public.Length -ne 87 -or $private.Length -ne 43) {
    Write-Err "Unexpected key length ($($public.Length) / $($private.Length)) - not written."
    exit 1
}

$lines = @(Get-Content $envFile)
foreach ($pair in @(@("VAPID_PUBLIC_KEY", $public), @("VAPID_PRIVATE_KEY", $private))) {
    $name = $pair[0]; $value = $pair[1]
    $found = $false
    $lines = @($lines | ForEach-Object {
        if ($_ -match "^\s*$name\s*=") { $found = $true; "$name=$value" } else { $_ }
    })
    if (-not $found) { $lines += "$name=$value" }
}
# No byte-order mark: PowerShell 5.1's "-Encoding utf8" writes one, and .env readers choke on it.
[System.IO.File]::WriteAllLines($envFile, [string[]]$lines, (New-Object System.Text.UTF8Encoding $false))

Write-Ok "VAPID keys written to infra\.env."
Write-Host "  Public key (safe to share; the app fetches it from /api/citizen/push/key):"
Write-Host "    $public"
Write-Host "  Restart the API for push to switch on:"
Write-Host "    powershell -ExecutionPolicy Bypass -File .\infra\stop-all.ps1"
Write-Host "    powershell -ExecutionPolicy Bypass -File .\infra\run-all.ps1 -Prod"
