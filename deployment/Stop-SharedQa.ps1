<#
.SYNOPSIS
Stops only the recorded QA candidate hosts while retaining KnOwl data, review history and deployment evidence.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+-[A-Za-z0-9.]+$')][string]$CandidateVersion,
    [string]$FeatureRoot='C:\elysium\Features\Active\KnOwl-Reviews'
)
$ErrorActionPreference = 'Stop'
$dockerManifest=Join-Path $FeatureRoot "artifacts/docker-qa/$CandidateVersion/manifest.json"
if(Test-Path -LiteralPath $dockerManifest){
    foreach($role in @(Get-Content -LiteralPath $dockerManifest | ConvertFrom-Json)){
        $containerName=($role.Image -split ':')[0]
        if($containerName -notmatch '^elys-qa-knowl-(controlplane|runtime|controlplane-mongo)$'){throw 'Unexpected QA container ownership.'}
        $container=& docker container ls -a --filter "name=^${containerName}$" --format '{{.Names}}'
        if(!$container){continue}
        $imageId=(& docker container inspect $containerName --format '{{.Image}}').Trim()
        if($imageId -ne $role.ImageId){throw 'QA container now belongs to a different candidate; it was not stopped.'}
        & docker stop $containerName
        if($LASTEXITCODE -ne 0){throw 'Could not stop the owned QA container.'}
    }
    return
}
$root = Join-Path $FeatureRoot "artifacts\qa\$CandidateVersion"
foreach ($role in @('control-plane-sql','runtime-sql','control-plane-mongo')) {
    $recordPath = Join-Path $root "$role\process.json"
    if (-not (Test-Path -LiteralPath $recordPath)) { continue }
    $record = Get-Content -LiteralPath $recordPath | ConvertFrom-Json
    $expectedRoot = [IO.Path]::GetFullPath((Join-Path $root "$role\app")) + [IO.Path]::DirectorySeparatorChar
    if (-not [IO.Path]::GetFullPath($record.Assembly).StartsWith($expectedRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'QA assembly path is outside the expected candidate.' }
    $running = Get-CimInstance Win32_Process -Filter "ProcessId=$($record.ProcessId)"
    if ($running) {
        if (-not $running.CommandLine.Contains($record.Assembly)) { throw 'QA process ownership changed.' }
        Stop-Process -Id $record.ProcessId
        Write-Output "Stopped verified QA host $role; data and artifacts retained."
    }
}
