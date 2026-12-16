<#
.SYNOPSIS
Prepares existing shared Athena documents for transactional contract reviews without changing lifecycle history.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('dev','qa')][string]$Environment)
$ErrorActionPreference = 'Stop'
$script = @'
const admin = db.getSiblingDB('admin');
if (!admin.auth(process.env.MONGO_INITDB_ROOT_USERNAME, process.env.MONGO_INITDB_ROOT_PASSWORD)) throw new Error('Authentication failed');
if (!admin.runCommand({hello:1}).isWritablePrimary) throw new Error('A replica-set primary is required');
const athena = db.getSiblingDB('Athena');
if (athena.getCollection('_elysiumInfrastructure').findOne({_id:'environment'})?.name !== 'ENV') throw new Error('Environment mismatch');
for (const name of ['Events','EventVersions','Commands','CommandVersions','SchemaTypes','SchemaTypeVersions','ContractFieldMetadataDefinitions','ContractFieldMetadataVersions','LanguageTypeMappings','LanguageTypeBundles','ContractArtifacts','ContractReviews']) {
  if (!athena.getCollectionNames().includes(name)) athena.createCollection(name);
}
for (const name of ['EventVersions','CommandVersions']) {
  athena.getCollection(name).updateMany({Revision:{$exists:false}},{$set:{Revision:Long(0)}});
  athena.getCollection(name).updateMany({ActiveReviewId:{$exists:false}},{$set:{ActiveReviewId:null}});
}
athena.ContractReviews.createIndex({Kind:1,VersionId:1,RequestedAtUtc:-1});
athena.ContractReviews.createIndex({Application:1,Decision:1,RequestedAtUtc:-1});
athena.ContractArtifacts.createIndex({ArtifactType:1,VersionId:1},{unique:true,name:'UX_Artifact_Source'});
athena.ContractArtifacts.createIndex({ArtifactType:1,ContractKey:1,VersionNumber:1},{unique:true,name:'UX_Artifact_Identity'});
athena.EventVersions.createIndex({EventDefinitionId:1,VersionNumber:1},{unique:true,name:'UX_Event_Version'});
athena.CommandVersions.createIndex({CommandDefinitionId:1,VersionNumber:1},{unique:true,name:'UX_Command_Version'});
print('Prepared Athena review collections and missing concurrency fields; lifecycle values and history preserved.');
'@
$script.Replace('ENV', $Environment) | & docker exec -i "elys-$Environment-mongodb" mongosh --quiet --norc --file /dev/stdin
if ($LASTEXITCODE -ne 0) { throw 'Mongo Reviews preparation failed.' }
