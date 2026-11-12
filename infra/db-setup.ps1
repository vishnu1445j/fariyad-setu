<#
.SYNOPSIS
  Creates the Fariyad Setu database and login role in the local PostgreSQL install.
.DESCRIPTION
  Reads infra\.env, connects once as the 'postgres' superuser using POSTGRES_ADMIN_PASSWORD,
  then creates the DB_USER role and DB_NAME database if they are missing.
  Safe to re-run: nothing that already exists is dropped or recreated. The role password is
  re-applied every time so infra\.env and the server never drift apart.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\infra\db-setup.ps1
#>
[CmdletBinding()]
param([switch]$Quiet)

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\_lib.ps1"

$envVars = Read-DotEnv
$dbHost  = Get-EnvValue $envVars "DB_HOST" "localhost"
$dbPort  = [int](Get-EnvValue $envVars "DB_PORT" "5432")
$dbName  = Get-EnvValue $envVars "DB_NAME" "fariyad"
$dbUser  = Get-EnvValue $envVars "DB_USER" "fariyad"
$dbPass  = Get-EnvValue $envVars "DB_PASSWORD"
$adminPw = Get-EnvValue $envVars "POSTGRES_ADMIN_PASSWORD"

if (-not $dbPass) {
    Write-Err "DB_PASSWORD is empty in infra\.env. Choose a password for the '$dbUser' role and run again."
    exit 1
}

$psql = Find-Psql
if (-not $psql) {
    Write-Err "psql.exe not found. Install PostgreSQL (setup-windows.ps1 does it), then open a NEW terminal."
    exit 1
}
if (-not $Quiet) { Write-Step "psql: $psql" }

if (-not (Test-PostgresReachable -DbHost $dbHost -Port $dbPort)) {
    Write-Err ("Nothing is listening on ${dbHost}:${dbPort}. Start the service:  Start-Service " + (Get-PostgresServiceName))
    exit 1
}

if (-not $adminPw) {
    $sec = Read-Host "POSTGRES_ADMIN_PASSWORD is empty. Password for the 'postgres' superuser" -AsSecureString
    $adminPw = [Runtime.InteropServices.Marshal]::PtrToStringAuto(
        [Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec))
}

# Double up single quotes so the password is a safe SQL string literal.
$dbPassSql = $dbPass.Replace("'", "''")

# \gexec runs the string produced by the SELECT, and only when the SELECT returns a row -
# which is how you get "CREATE ... IF NOT EXISTS" for roles and databases in plain psql.
$sql = @"
SELECT 'CREATE ROLE "$dbUser" WITH LOGIN'
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '$dbUser')\gexec

-- Password is set here, not inside the \gexec string, so it needs escaping only once.
ALTER ROLE "$dbUser" WITH LOGIN PASSWORD '$dbPassSql';

SELECT 'CREATE DATABASE "$dbName" OWNER "$dbUser" ENCODING ''UTF8'' TEMPLATE template0'
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = '$dbName')\gexec

ALTER DATABASE "$dbName" OWNER TO "$dbUser";
GRANT ALL PRIVILEGES ON DATABASE "$dbName" TO "$dbUser";
"@

$tmp = Join-Path $env:TEMP "fariyad-db-setup-$PID.sql"
try {
    # psql expects UTF-8 without a BOM.
    [IO.File]::WriteAllText($tmp, $sql, (New-Object Text.UTF8Encoding $false))

    Write-Step "Creating role '$dbUser' and database '$dbName' on ${dbHost}:${dbPort} ..."
    $env:PGPASSWORD = $adminPw
    & $psql -v ON_ERROR_STOP=1 -h $dbHost -p $dbPort -U postgres -d postgres -f $tmp
    if ($LASTEXITCODE -ne 0) {
        Write-Err "psql failed as the 'postgres' superuser. Check POSTGRES_ADMIN_PASSWORD in infra\.env."
        exit 1
    }

    # PostgreSQL 15+ locks down the public schema, and schema grants must be made
    # from inside the target database, so this is a second connection.
    $grant = "GRANT ALL ON SCHEMA public TO ""$dbUser""; ALTER SCHEMA public OWNER TO ""$dbUser"";"
    & $psql -v ON_ERROR_STOP=1 -h $dbHost -p $dbPort -U postgres -d $dbName -c $grant
    if ($LASTEXITCODE -ne 0) { Write-Warn "Could not re-own schema public; EF Core migrations may fail later." }
}
finally {
    Remove-Item $tmp -ErrorAction SilentlyContinue
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
}

# Prove the application role itself can log in - this is the Step 1 acceptance check.
Write-Step "Verifying login as '$dbUser' ..."
try {
    $env:PGPASSWORD = $dbPass
    $out = & $psql -t -A -h $dbHost -p $dbPort -U $dbUser -d $dbName -c "SELECT current_user || ' @ ' || current_database() || ' | ' || version();"
    if ($LASTEXITCODE -ne 0) { Write-Err "Login as '$dbUser' failed."; exit 1 }
    Write-Ok (($out -join " ").Trim())
}
finally {
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
}

Write-Ok "Database ready. The API will use:"
Write-Host "       Host=$dbHost;Port=$dbPort;Database=$dbName;Username=$dbUser;Password=***" -ForegroundColor Gray
