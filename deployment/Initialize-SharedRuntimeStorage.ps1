<#
.SYNOPSIS
Initializes an isolated Runtime SQL schema and principal in shared Elysium Athena.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('dev','qa')][string]$Environment,
    [string]$InfrastructureRoot = 'C:\elysium\infrastructure'
)
$ErrorActionPreference = 'Stop'
$settingsPath = Join-Path $InfrastructureRoot "$Environment\.env"
$settings = @{}
Get-Content -LiteralPath $settingsPath | ForEach-Object {
    if ($_ -match '^([^#=]+)=(.*)$') { $settings[$matches[1]] = $matches[2] }
}
$newPassword = -not $settings.ContainsKey('SQL_RUNTIME_PASSWORD')
$runtimePassword = if ($newPassword) {
    'ElysRuntime' + [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)) + '7'
} else { $settings.SQL_RUNTIME_PASSWORD }
if ($runtimePassword -notmatch '^[A-Za-z0-9]+$') { throw 'Unexpected Runtime password format.' }
$newPasswordFlag = if ($newPassword) { '1' } else { '0' }
$sql = @"
SET XACT_ABORT ON;
USE [Athena];
IF NOT EXISTS (SELECT 1 FROM dbo.ElysiumInfrastructure WHERE Id=1 AND EnvironmentName=N'$Environment')
    THROW 50001, 'Environment identity mismatch', 1;
IF $newPasswordFlag=1 AND SUSER_ID(N'athena_runtime') IS NOT NULL
    THROW 50002, 'Existing Runtime login has no recorded password; restore its secret before retrying.', 1;
BEGIN TRANSACTION;
IF SUSER_ID(N'athena_runtime') IS NULL
    CREATE LOGIN [athena_runtime] WITH PASSWORD=N'$runtimePassword', CHECK_POLICY=ON;
IF SCHEMA_ID(N'knowl_runtime') IS NULL EXEC(N'CREATE SCHEMA [knowl_runtime] AUTHORIZATION [dbo]');
IF USER_ID(N'athena_runtime') IS NULL
    CREATE USER [athena_runtime] FOR LOGIN [athena_runtime] WITH DEFAULT_SCHEMA=[knowl_runtime];
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name=N'athena_runtime' AND default_schema_name=N'knowl_runtime')
    THROW 50003, 'Existing Runtime user has an unexpected default schema.', 1;
GRANT CREATE TABLE TO [athena_runtime];
GRANT SELECT, INSERT, UPDATE, DELETE, ALTER, REFERENCES ON SCHEMA::[knowl_runtime] TO [athena_runtime];
DENY SELECT, INSERT, UPDATE, DELETE, ALTER, REFERENCES ON SCHEMA::[dbo] TO [athena_runtime];
COMMIT;
SELECT DB_NAME() AS DatabaseName, N'knowl_runtime' AS RuntimeSchema;
"@
$sql | & docker exec -i "elys-$Environment-sqlserver" bash -ec 'SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b'
if ($LASTEXITCODE -ne 0) { throw 'Runtime schema/principal initialization failed.' }
if ($newPassword) {
    Add-Content -LiteralPath $settingsPath -Value "`nSQL_RUNTIME_PASSWORD=$runtimePassword"
}
Write-Output "Runtime principal initialized in $Environment Athena; dbo access denied."
