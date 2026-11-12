# infra/_lib.ps1 - shared helpers for the Fariyad Setu scripts. Dot-source it:
#   . "$PSScriptRoot\_lib.ps1"

function Get-RepoRoot {
    Split-Path -Parent $PSScriptRoot
}

# Reads infra\.env into a hashtable. Ignores blank lines and # comments.
function Read-DotEnv {
    param([string]$Path = (Join-Path $PSScriptRoot ".env"))
    if (-not (Test-Path $Path)) {
        throw "infra\.env not found. Run:  Copy-Item infra\.env.example infra\.env   then fill it in."
    }
    $env = @{}
    foreach ($line in (Get-Content -Path $Path -Encoding UTF8)) {
        $t = $line.Trim()
        if ($t -eq "" -or $t.StartsWith("#")) { continue }
        $i = $t.IndexOf("=")
        if ($i -lt 1) { continue }
        $k = $t.Substring(0, $i).Trim()
        $v = $t.Substring($i + 1).Trim()
        # strip one layer of surrounding quotes, and any trailing inline comment on an unquoted value
        if ($v.Length -ge 2 -and (($v.StartsWith('"') -and $v.EndsWith('"')) -or ($v.StartsWith("'") -and $v.EndsWith("'")))) {
            $v = $v.Substring(1, $v.Length - 2)
        } elseif ($v -match '\s+#') {
            $v = ($v -split '\s+#')[0].Trim()
        }
        $env[$k] = $v
    }
    return $env
}

function Get-EnvValue {
    param([hashtable]$Env, [string]$Key, [string]$Default = "")
    if ($Env.ContainsKey($Key) -and $Env[$Key] -ne "") { return $Env[$Key] }
    return $Default
}

# psql is not put on PATH by the PostgreSQL installer, so look in the usual places too.
function Find-Psql {
    $c = Get-Command psql -ErrorAction SilentlyContinue
    if ($c) { return $c.Source }
    $roots = @("$env:ProgramFiles\PostgreSQL", "${env:ProgramFiles(x86)}\PostgreSQL")
    foreach ($r in $roots) {
        if (-not (Test-Path $r)) { continue }
        $hit = Get-ChildItem $r -Directory -ErrorAction SilentlyContinue |
               Sort-Object Name -Descending |
               ForEach-Object { Join-Path $_.FullName "bin\psql.exe" } |
               Where-Object { Test-Path $_ } |
               Select-Object -First 1
        if ($hit) { return $hit }
    }
    return $null
}

# True if something is listening on the Postgres port.
function Test-PostgresReachable {
    param([string]$DbHost = "localhost", [int]$Port = 5432)
    try {
        $r = Test-NetConnection -ComputerName $DbHost -Port $Port -InformationLevel Quiet -WarningAction SilentlyContinue
        return [bool]$r
    } catch { return $false }
}

function Write-Step { param([string]$Msg) Write-Host "==> $Msg" -ForegroundColor Cyan }
function Write-Ok   { param([string]$Msg) Write-Host "[OK]   $Msg" -ForegroundColor Green }
function Write-Warn { param([string]$Msg) Write-Host "[WARN] $Msg" -ForegroundColor Yellow }
function Write-Err  { param([string]$Msg) Write-Host "[FAIL] $Msg" -ForegroundColor Red }
