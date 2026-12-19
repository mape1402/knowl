<#
.SYNOPSIS
Prepares existing shared KnOwl documents for transactional contract reviews without changing lifecycle history.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('dev','qa')][string]$Environment)
$ErrorActionPreference = 'Stop'
$script = @'
const admin = db.getSiblingDB('admin');
if (!admin.auth(process.env.MONGO_INITDB_ROOT_USERNAME, process.env.MONGO_INITDB_ROOT_PASSWORD)) throw new Error('Authentication failed');
if (!admin.runCommand({hello:1}).isWritablePrimary) throw new Error('A replica-set primary is required');
const knowl = db.getSiblingDB('KnOwl');
if (knowl.getCollection('_elysiumInfrastructure').findOne({_id:'environment'})?.name !== 'ENV') throw new Error('Environment mismatch');
for (const name of ['Events','EventVersions','Commands','CommandVersions','SchemaTypes','SchemaTypeVersions','ContractFieldMetadataDefinitions','ContractFieldMetadataVersions','LanguageTypeMappings','LanguageTypeBundles','ContractArtifacts','ContractReviews']) {
  if (!knowl.getCollectionNames().includes(name)) knowl.createCollection(name);
}
for (const name of ['EventVersions','CommandVersions']) {
  knowl.getCollection(name).updateMany({Revision:{$exists:false}},{$set:{Revision:Long(0)}});
  knowl.getCollection(name).updateMany({ActiveReviewId:{$exists:false}},{$set:{ActiveReviewId:null}});
}
knowl.ContractReviews.createIndex({Kind:1,VersionId:1,RequestedAtUtc:-1});
knowl.ContractReviews.createIndex({Application:1,Decision:1,RequestedAtUtc:-1});
knowl.ContractArtifacts.createIndex({ArtifactType:1,VersionId:1},{unique:true,name:'UX_Artifact_Source'});
knowl.ContractArtifacts.createIndex({ArtifactType:1,ContractKey:1,VersionNumber:1},{unique:true,name:'UX_Artifact_Identity'});
for (const [collection,parent,name] of [['EventVersions','EventDefinitionId','UX_Event_Version'],['CommandVersions','CommandDefinitionId','UX_Command_Version']]) {
  const target = knowl.getCollection(collection);
  target.createIndex({[parent]:1,VersionNumber:1},{unique:true,name:name+'_Assigned',partialFilterExpression:{VersionNumber:{$gt:''}}});
  if (target.getIndexes().some(x=>x.name===name)) target.dropIndex(name);
}
print('Prepared KnOwl review collections and missing concurrency fields; lifecycle values and history preserved.');
'@
$script.Replace('ENV', $Environment) | & docker exec -i "elys-$Environment-mongodb" mongosh --quiet --norc --file /dev/stdin
if ($LASTEXITCODE -ne 0) { throw 'Mongo Reviews preparation failed.' }
