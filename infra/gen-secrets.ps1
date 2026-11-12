<#
.SYNOPSIS
  Fills the empty JWT_SECRET / ENCRYPTION_KEY / DB_PASSWORD values in infra\.env.
.DESCRIPTION
  Creates infra\.env from .env.example if it is missing, then fills only the keys that are
  still blank. Existing values are never overwritten. VAPID push keys come later (Step 8).
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\infra\gen-secrets.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\_lib.ps1"

$envPath = "$PSScriptRoot\.env"
if (-not (Test-Path $envPath)) {
    Copy-Item "$PSScriptRoot\.env.example" $envPath
    Write-Ok "Created infra\.env from .env.example"
}

function New-RandomBase64 {
    param([int]$Bytes = 32)
    $b = New-Object byte[] $Bytes
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
    [Convert]::ToBase64String($b)
}

# Base64 is fine in .env but awkward to retype, so the DB password uses a plain alphabet
# with the easily confused characters (0 O 1 l I) left out.
function New-RandomPassword {
    param([int]$Length = 24)
    $alphabet = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789"
    -join (1..$Length | ForEach-Object { $alphabet[(Get-Random -Maximum $alphabet.Length)] })
}

$targets = @{
    "JWT_SECRET"     = { New-RandomBase64 48 }
    "ENCRYPTION_KEY" = { New-RandomBase64 32 }
    "DB_PASSWORD"    = { New-RandomPassword 24 }
}

$lines   = Get-Content $envPath -Encoding UTF8
$changed = @()
for ($i = 0; $i -lt $lines.Count; $i++) {
    foreach ($key in @($targets.Keys)) {
        if ($lines[$i] -match "^\s*$key\s*=\s*$") {
            $lines[$i] = "$key=" + (& $targets[$key])
            $changed += $key
        }
    }
}

if ($changed.Count -gt 0) {
    Set-Content -Path $envPath -Value $lines -Encoding UTF8
    Write-Ok ("Filled: " + ($changed -join ", "))
} else {
    Write-Ok "Nothing to fill - all three already have values."
}

Write-Host ""
Write-Host "Still to set by hand in infra\.env:" -ForegroundColor Gray
Write-Host "  POSTGRES_ADMIN_PASSWORD  - the 'postgres' password chosen during the PostgreSQL install" -ForegroundColor Gray
Write-Host "Then run:  powershell -ExecutionPolicy Bypass -File .\infra\db-setup.ps1" -ForegroundColor Gray
