<#
.SYNOPSIS
Allows unnumbered contract drafts while preserving uniqueness of assigned versions.
.DESCRIPTION
Changes indexes only in shared KnOwl. Retains every row, document, review and artifact.
Rollback refuses duplicate unnumbered drafts and retains the replacement constraint.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('dev','qa')][string]$Environment,
    [switch]$Rollback
)
$ErrorActionPreference = 'Stop'
$sql = @'
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
USE [KnOwl];
IF NOT EXISTS (SELECT 1 FROM dbo.ElysiumInfrastructure WHERE Id=1 AND EnvironmentName=N'ENV')
    THROW 50001, 'Environment mismatch', 1;
BEGIN TRANSACTION;
'@
foreach ($entry in @(@('EventVersions','EventDefinitionId'), @('CommandVersions','CommandDefinitionId'))) {
    $table = $entry[0]; $parent = $entry[1]; $index = "IX_${table}_${parent}_VersionNumber"
    $filter = if ($Rollback) { '' } else { " WHERE [VersionNumber] <> ''" }
    $filtered = if ($Rollback) { 0 } else { 1 }
    $sql += @"

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.$table') AND name=N'$index' AND is_unique=1 AND has_filter=$filtered)
BEGIN
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.$table') AND name=N'$index')
        DROP INDEX [$index] ON dbo.[$table];
    CREATE UNIQUE INDEX [$index] ON dbo.[$table] ([$parent], [VersionNumber])$filter;
END;

"@
}
$sql += "COMMIT; SELECT N'KnOwl version indexes prepared' AS Result;"
$sql.Replace('ENV', $Environment) | & docker exec -i "elys-$Environment-sqlserver" bash -ec 'SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b'
if ($LASTEXITCODE -ne 0) { throw 'SQL draft index change failed and was rolled back.' }
$mongo = @'
const admin = db.getSiblingDB('admin');
if (!admin.auth(process.env.MONGO_INITDB_ROOT_USERNAME, process.env.MONGO_INITDB_ROOT_PASSWORD)) throw new Error('Authentication failed');
if (!admin.runCommand({hello:1}).isWritablePrimary) throw new Error('Replica-set primary required');
const knowl = db.getSiblingDB('KnOwl');
if (knowl.getCollection('_elysiumInfrastructure').findOne({_id:'environment'})?.name !== 'ENV') throw new Error('Environment mismatch');
for (const [collection, parent, name] of [['EventVersions','EventDefinitionId','UX_Event_Version'],['CommandVersions','CommandDefinitionId','UX_Command_Version']]) {
  const target = knowl.getCollection(collection);
  const assigned = name + '_Assigned';
  const key = {[parent]:1,VersionNumber:1};
  if (ROLLBACK) {
    // Restore the stricter index before removing assigned-version protection.
    target.createIndex(key,{unique:true,name});
    if (target.getIndexes().some(x=>x.name===assigned)) target.dropIndex(assigned);
  } else {
    // Keep the old constraint until its replacement has finished building.
    target.createIndex(key,{unique:true,name:assigned,partialFilterExpression:{VersionNumber:{$gt:''}}});
    if (target.getIndexes().some(x=>x.name===name)) target.dropIndex(name);
  }
}
print('KnOwl version indexes prepared; data and review history retained.');
'@
$mongo.Replace('ENV',$Environment).Replace('ROLLBACK', $Rollback.IsPresent.ToString().ToLowerInvariant()) |
    & docker exec -i "elys-$Environment-mongodb" mongosh --quiet --norc --file /dev/stdin
if ($LASTEXITCODE -ne 0) { throw 'Mongo draft index change failed; inspect provider state before retrying.' }
