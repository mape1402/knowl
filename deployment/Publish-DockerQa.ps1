<#
.SYNOPSIS
Builds immutable KnOwl test host images and deploys them on shared QA infrastructure.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+-[A-Za-z0-9.]+$')][string]$CandidateVersion,
    [string]$FeatureRoot='C:\elysium\Features\Active\KnOwl-Test-Environments',
    [string]$InfrastructureRoot='C:\elysium\infrastructure'
)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
if(& git -C $repo status --porcelain){throw 'Commit the candidate before Docker promotion.'}
$source=(& git -C $repo rev-parse HEAD).Trim()
$evidence=Join-Path $FeatureRoot 'artifacts'
$qualification=Get-Content -LiteralPath (Join-Path $evidence 'qualification.json') | ConvertFrom-Json
if($qualification.SourceCommit -ne $source -or $qualification.Candidate -ne $CandidateVersion){throw 'Qualification must identify this exact committed candidate.'}
foreach($framework in @('net9.0','net10.0')){
    [xml]$results=Get-Content -LiteralPath (Join-Path $evidence "tests-$framework.trx")
    if([int]$results.TestRun.ResultSummary.Counters.failed -ne 0 -or [int]$results.TestRun.ResultSummary.Counters.passed -lt 2583){throw 'Full qualification is required before promotion.'}
}
Import-Module (Join-Path $PSScriptRoot 'KnOwlEnvironment.psm1') -Force
$destination=Join-Path $evidence "docker-qa/$CandidateVersion"
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$secretRoot=Join-Path $InfrastructureRoot 'qa/.secrets/knowl'
New-Item -ItemType Directory -Path $secretRoot -Force | Out-Null
$identity=[Security.Principal.WindowsIdentity]::GetCurrent().Name
& icacls $secretRoot /inheritance:r /grant:r "${identity}:(OI)(CI)F" 'SYSTEM:(OI)(CI)F' | Out-Null
if($LASTEXITCODE -ne 0){throw 'Could not protect QA host secrets.'}
$baseImage='mcr.microsoft.com/dotnet/aspnet:10.0'
& docker pull $baseImage *> (Join-Path $destination 'base-image.log')
if($LASTEXITCODE -ne 0){throw 'ASP.NET runtime image pull failed.'}
$baseDigest=(& docker image inspect $baseImage --format '{{index .RepoDigests 0}}').Trim()
$manifest=@()
$services=[ordered]@{}
foreach($role in @(
    @{Name='control-plane-sql';Service='knowl-controlplane';Id='knowl';Project='KnOwl.ControlPlaneHost.Sample';Port=5194;Path='/contracts/events'},
    @{Name='runtime-sql';Service='knowl-runtime';Id='knowl-rt';Project='KnOwl.RuntimeHost.Sample';Port=5195;Path='/ControlPlanes'},
    @{Name='control-plane-mongo';Service='knowl-controlplane-mongo';Id='knowl-mongo';Project='KnOwl.ControlPlaneHost.Mongo.Sample';Port=5196;Path='/contracts/events'}
)){
    $service="elys-qa-$($role.Service)"
    $image="${service}:$CandidateVersion"
    $roleRoot=Join-Path $destination $role.Name
    $app=Join-Path $roleRoot 'app'
    $marker=Join-Path $roleRoot 'image.json'
    $project=Join-Path $repo "samples/$($role.Project)/$($role.Project).csproj"
    New-Item -ItemType Directory -Path $roleRoot -Force | Out-Null
    $existing=& docker image ls --quiet $image
    if($existing){
        if(!(Test-Path -LiteralPath $marker)){throw 'An existing candidate image has no owned verification record.'}
        $record=Get-Content -LiteralPath $marker | ConvertFrom-Json
        if($record.SourceCommit -ne $source -or $record.ImageId -ne (& docker image inspect $image --format '{{.Id}}').Trim()){throw 'Immutable candidate image identity mismatch.'}
    }else{
        if(Test-Path -LiteralPath $app){throw 'A partial publish was retained. Inspect it and choose a new candidate version.'}
        & dotnet publish $project -c Release -f net10.0 -r linux-x64 --self-contained false -p:UseAppHost=false "-p:Version=$CandidateVersion" "-p:PackageVersion=$CandidateVersion" "-p:RestoreConfigFile=C:\elysium\Features\Active\KnOwl-UI-Zoorce-Migration\artifacts\NuGet.Config" -o $app -v quiet *> (Join-Path $roleRoot 'publish.log')
        if($LASTEXITCODE -ne 0){throw "Linux publication failed for $($role.Name)."}
        & docker build -f (Join-Path $PSScriptRoot 'Dockerfile.qa') --build-arg "BASE_IMAGE=$baseDigest" --build-arg "HOST_ASSEMBLY=$($role.Project).dll" --build-arg "SOURCE_COMMIT=$source" -t $image $roleRoot *> (Join-Path $roleRoot 'docker-build.log')
        if($LASTEXITCODE -ne 0){throw "Docker build failed for $($role.Name)."}
        $record=@{Candidate=$CandidateVersion;SourceCommit=$source;BaseImage=$baseDigest;Image=$image;ImageId=(& docker image inspect $image --format '{{.Id}}').Trim();Role=$role.Name;Database='KnOwl';Environment='qa';PublicUrl="https://$($role.Id)-qa.iisy.app$($role.Path)"}
        $record | ConvertTo-Json | Set-Content -LiteralPath $marker
    }
    $values=Get-KnOwlEnvironment -Environment qa -Role $role.Name -Docker -InfrastructureRoot $InfrastructureRoot
    $values.TestHosting__Candidate=$CandidateVersion
    $values.TestHosting__SourceCommit=$source
    $values.ASPNETCORE_URLS='http://+:8080'
    $values.AllowedHosts="localhost;127.0.0.1;$service;$($role.Id)-qa.iisy.app"
    $values.PublicIngress__KnownProxy='172.23.0.254'
    $values.Logging__LogLevel__Default='Warning'
    $values.Logging__LogLevel__Microsoft='Warning'
    $secretFile=Join-Path $secretRoot "$($role.Name).env"
    $values.GetEnumerator() | Sort-Object Name | ForEach-Object {"$($_.Key)=$($_.Value)"} | Set-Content -LiteralPath $secretFile
    $services[$service]=@{image=$image;container_name=$service;restart='unless-stopped';env_file=@($secretFile);ports=@("127.0.0.1:$($role.Port):8080");networks=@('elys-qa-network');mem_limit='768m';cpus=1;healthcheck=@{test=@('CMD-SHELL','bash -ec ''exec 3<>/dev/tcp/127.0.0.1/8080; printf "GET /test-host/identity HTTP/1.0\r\nHost: localhost\r\n\r\n" >&3; head -n1 <&3 | grep -q " 200 "''');interval='10s';timeout='5s';retries=20;start_period='60s'}}
    $manifest+=$record
}
$compose=Join-Path $InfrastructureRoot 'qa/knowl.compose.json'
@{name='elys-qa-knowl';services=$services;networks=@{'elys-qa-network'=@{external=$true;name='elys-qa-network'}}} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $compose
& docker compose -f $compose config --quiet
if($LASTEXITCODE -ne 0){throw 'Invalid KnOwl QA Compose.'}
& docker compose -f $compose up -d --no-build --wait --wait-timeout 240 *> (Join-Path $destination 'compose-up.log')
if($LASTEXITCODE -ne 0){throw 'KnOwl QA containers did not become healthy. Inspect the retained per-role logs.'}
$manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $destination 'manifest.json')
$manifest | Select-Object Role,Image,PublicUrl | Format-Table -AutoSize
