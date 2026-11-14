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

# The PostgreSQL installer does not put psql on PATH, and the install folder is whatever
# the person chose (ours is on D: because C: was short of space). So: PATH first, then ask
# the running service where its binaries are, and only then guess at the usual folders.
function Find-PostgresBin {
    $svc = Get-CimInstance Win32_Service -Filter "Name LIKE 'postgresql%'" -ErrorAction SilentlyContinue |
           Select-Object -First 1
    if (-not $svc -or -not $svc.PathName) { return $null }
    # PathName looks like: "D:\postgresql\bin\pg_ctl.exe" runservice -N "..." -D "..."
    if ($svc.PathName -match '"?([^"]*\\bin)\\pg_ctl\.exe"?') { return $Matches[1] }
    return $null
}

function Find-Psql {
    $c = Get-Command psql -ErrorAction SilentlyContinue
    if ($c) { return $c.Source }

    $bin = Find-PostgresBin
    if ($bin) {
        $hit = Join-Path $bin "psql.exe"
        if (Test-Path $hit) { return $hit }
    }

    $roots = @("$env:ProgramFiles\PostgreSQL", "${env:ProgramFiles(x86)}\PostgreSQL",
               "C:\PostgreSQL", "D:\PostgreSQL", "D:\postgresql")
    foreach ($r in $roots) {
        if (-not (Test-Path $r)) { continue }
        $direct = Join-Path $r "bin\psql.exe"
        if (Test-Path $direct) { return $direct }
        $hit = Get-ChildItem $r -Directory -ErrorAction SilentlyContinue |
               Sort-Object Name -Descending |
               ForEach-Object { Join-Path $_.FullName "bin\psql.exe" } |
               Where-Object { Test-Path $_ } |
               Select-Object -First 1
        if ($hit) { return $hit }
    }
    return $null
}

# Name of the installed PostgreSQL service, e.g. postgresql-x64-18. Used in error messages
# so we never tell anyone to start a service that does not exist on their machine.
function Get-PostgresServiceName {
    $svc = Get-Service -Name "postgresql*" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($svc) { return $svc.Name }
    return "postgresql-x64-18"
}

# Process IDs listening on a TCP port.
# Get-NetTCPConnection is the obvious way, but it returns nothing in some restricted shells,
# so netstat is used as a second opinion rather than trusting an empty result.
function Get-ListenerPid {
    param([int]$Port)

    $pids = @()
    try {
        $pids = @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction Stop |
                  Select-Object -ExpandProperty OwningProcess)
    } catch {
        $pids = @()
    }

    if ($pids.Count -eq 0) {
        $pattern = "^\s+TCP\s+\S+:$Port\s+\S+\s+LISTENING\s+(\d+)\s*$"
        $pids = @(netstat -ano | Select-String -Pattern $pattern |
                  ForEach-Object { [int]$_.Matches[0].Groups[1].Value })
    }

    return @($pids | Where-Object { $_ -gt 0 } | Select-Object -Unique)
}

# Reads infra\.run-pids.json as a flat list of { name, pid, port, title }.
# Windows PowerShell 5.1's ConvertFrom-Json emits a JSON array as ONE object, so
# @(... | ConvertFrom-Json) would give a one-element list holding the whole array.
# Piping through ForEach-Object enumerates it properly.
function Read-RunPids {
    param([string]$Path = (Join-Path $PSScriptRoot ".run-pids.json"))
    if (-not (Test-Path $Path)) { return @() }
    try { $parsed = Get-Content $Path -Raw | ConvertFrom-Json } catch { return @() }
    return @($parsed | ForEach-Object { $_ })
}

# Stops a process and everything it started, children first.
# A run-all window is a chain - powershell -> "dotnet run" -> FariyadSetu.Api.exe, or
# powershell -> npm -> node - so stopping the window alone leaves the real server running.
function Stop-ProcessTree {
    param([int]$ProcessId)

    $children = @(Get-CimInstance Win32_Process -Filter "ParentProcessId = $ProcessId" -ErrorAction SilentlyContinue)
    foreach ($child in $children) {
        Stop-ProcessTree -ProcessId $child.ProcessId
    }
    Stop-Process -Id $ProcessId -Force -ErrorAction SilentlyContinue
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
