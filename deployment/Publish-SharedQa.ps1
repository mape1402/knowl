<#
.SYNOPSIS
Publishes the qualified immutable candidate to shared Elysium QA and starts loopback-only manual review hosts.
#>
[CmdletBinding()]
param(
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+-[A-Za-z0-9.]+$')][string]$CandidateVersion = '2.4.6-ec55.3',
    [string]$FeatureRoot = 'C:\elysium\Features\Active\KnOwl-Reviews',
    [string]$InfrastructureRoot = 'C:\elysium\infrastructure'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$qualification = Join-Path $FeatureRoot "artifacts\full-qualification\$CandidateVersion"
foreach ($framework in @('net9.0','net10.0')) {
    $path = Join-Path $qualification "full-$framework.trx"
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing qualification: $framework" }
    [xml]$results = Get-Content -LiteralPath $path
    if ([int]$results.TestRun.ResultSummary.Counters.failed -ne 0 -or [int]$results.TestRun.ResultSummary.Counters.passed -lt 2300) {
        throw "Qualification did not pass: $framework"
    }
}
$packages = Join-Path $FeatureRoot "artifacts\knowl-packages\$CandidateVersion"
$hashes = Get-Content -LiteralPath (Join-Path $qualification 'packages-sha256.json') | ConvertFrom-Json
foreach ($package in $hashes) {
    if ((Get-FileHash -LiteralPath (Join-Path $packages $package.Package) -Algorithm SHA256).Hash -ne $package.Hash) { throw 'Candidate package hash mismatch.' }
}
$settings = @{}
Get-Content -LiteralPath (Join-Path $InfrastructureRoot 'qa\.env') | ForEach-Object {
    if ($_ -match '^([^#=]+)=(.*)$') { $settings[$matches[1]] = $matches[2] }
}
if ([string]::IsNullOrWhiteSpace($settings.SQL_RUNTIME_PASSWORD)) { throw 'Initialize shared QA Runtime storage before publishing.' }
$root = Join-Path $FeatureRoot "artifacts\qa\$CandidateVersion"
New-Item -ItemType Directory -Path $root -Force | Out-Null
$roles = @(
    @{Name='control-plane-sql';Project='KnOwl.ControlPlaneHost.Sample';Port=5194;Health='/contracts/reviews';Modules=@('KnOwl.ControlPlane','KnOwl.ControlPlane.Application','KnOwl.ControlPlane.Storage.EntityFramework','KnOwl.ControlPlane.WebUI','KnOwl.WebUI.Shell')},
    @{Name='runtime-sql';Project='KnOwl.RuntimeHost.Sample';Port=5195;Health='/';Modules=@('KnOwl.Runtime','KnOwl.Runtime.Application','KnOwl.Runtime.Storage.EntityFramework','KnOwl.Runtime.WebUI','KnOwl.WebUI.Shell')},
    @{Name='control-plane-mongo';Project='KnOwl.ControlPlaneHost.Mongo.Sample';Port=5196;Health='/contracts/reviews';Modules=@('KnOwl.ControlPlane','KnOwl.ControlPlane.Application','KnOwl.ControlPlane.Storage.EntityFramework','KnOwl.ControlPlane.WebUI','KnOwl.WebUI.Shell')}
)
$manifest = @()
foreach ($role in $roles) {
    $destination = Join-Path $root $role.Name
    $application = Join-Path $destination 'app'
    $publishMarker = Join-Path $destination 'publish-verified.json'
    $project = Join-Path $repo "samples\$($role.Project)\$($role.Project).csproj"
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    if ((Test-Path -LiteralPath $application) -and -not (Test-Path -LiteralPath $publishMarker)) {
        throw "An incomplete publish is preserved for $($role.Name). Inspect it and use a fresh candidate output instead of reusing partial files."
    }
    if (-not (Test-Path -LiteralPath $application)) {
        & dotnet publish $project -c Release -f net10.0 --no-build --no-restore "-p:Version=$CandidateVersion" "-p:PackageVersion=$CandidateVersion" -o $application -v quiet *> (Join-Path $destination 'publish.log')
        if ($LASTEXITCODE -ne 0) { throw "Publish failed for $($role.Name); inspect publish.log." }
    }
    $verifiedModules = @()
    $sourceCommit = $null
    foreach ($module in $role.Modules) {
        $archive = [System.IO.Compression.ZipFile]::OpenRead((Join-Path $packages "$module.$CandidateVersion.nupkg"))
        try {
            $entry = $archive.GetEntry("lib/net10.0/$module.dll")
            if ($null -eq $entry) { throw "Candidate package has no net10 assembly: $module" }
            $stream = $entry.Open()
            try { $expectedHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) } finally { $stream.Dispose() }
            $actualHash = (Get-FileHash -LiteralPath (Join-Path $application "$module.dll") -Algorithm SHA256).Hash
            if ($actualHash -ne $expectedHash) { throw "Published module differs from the qualified package: $module" }
            $verifiedModules += @{Module=$module;Sha256=$actualHash}
            if ($null -eq $sourceCommit) {
                $reader = [IO.StreamReader]::new($archive.GetEntry("$module.nuspec").Open())
                try { [xml]$specification = $reader.ReadToEnd(); $sourceCommit = [string]$specification.package.metadata.repository.commit } finally { $reader.Dispose() }
            }
        } finally { $archive.Dispose() }
    }
    $assembly = Join-Path $application "$($role.Project).dll"
    $hostHash = (Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash
    $builtHost = Join-Path $repo "samples\$($role.Project)\bin\Release\net10.0\$($role.Project).dll"
    if ($hostHash -ne (Get-FileHash -LiteralPath $builtHost -Algorithm SHA256).Hash) { throw 'Published host differs from its qualified build.' }
    $assetPaths = if ($role.Name -eq 'runtime-sql') {
        @('wwwroot\_content\KnOwl.Runtime.WebUI\css\runtime.css','wwwroot\_content\KnOwl.Runtime.WebUI\js\knowl-runtime-connections.js')
    } else {
        @('wwwroot\_content\KnOwl.ControlPlane.WebUI\css\site.css','wwwroot\_content\KnOwl.ControlPlane.WebUI\js\knowl-reviews.js')
    }
    $assetHashes = foreach ($asset in $assetPaths) {
        @{Path=$asset;Sha256=(Get-FileHash -LiteralPath (Join-Path $application $asset) -Algorithm SHA256).Hash}
    }
    @{Candidate=$CandidateVersion;SourceCommit=$sourceCommit;HostSha256=$hostHash;Modules=$verifiedModules;Assets=$assetHashes} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $publishMarker
    $url = "http://127.0.0.1:$($role.Port)"
    $recordPath = Join-Path $destination 'process.json'
    $running = $null
    if (Test-Path -LiteralPath $recordPath) {
        $record = Get-Content -LiteralPath $recordPath | ConvertFrom-Json
        $running = Get-CimInstance Win32_Process -Filter "ProcessId=$($record.ProcessId)"
        if ($running -and -not $running.CommandLine.Contains($assembly)) { throw 'Recorded QA process ownership changed.' }
    }
    if (-not $running) {
        $environmentValues = @{
            ASPNETCORE_ENVIRONMENT='QA';ASPNETCORE_URLS=$url
            EntraId__TenantId='';EntraId__ClientId='';EntraId__ClientSecret=''
        }
        switch ($role.Name) {
            'control-plane-sql' { $environmentValues.ConnectionStrings__KnOwlDb = "Server=127.0.0.1,14336;Database=Athena;User Id=athena;Password=$($settings.SQL_ATHENA_PASSWORD);Encrypt=True;TrustServerCertificate=True" }
            'runtime-sql' {
                $environmentValues.ConnectionStrings__KnOwlRuntimeDb = "Server=127.0.0.1,14336;Database=Athena;User Id=athena_runtime;Password=$($settings.SQL_RUNTIME_PASSWORD);Encrypt=True;TrustServerCertificate=True"
                $environmentValues.RuntimeStorage__Schema='knowl_runtime'
            }
            'control-plane-mongo' {
                $environmentValues.ConnectionStrings__KnOwlDb = "mongodb://athena:$($settings.MONGO_ATHENA_PASSWORD)@127.0.0.1:27020/Athena?authSource=Athena&replicaSet=elys-qa-rs&directConnection=true"
                $environmentValues.Mongo__DatabaseName='Athena'
            }
        }
        $stamp = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ')
        $process = Start-Process -FilePath 'dotnet' -ArgumentList @('exec',('"'+$assembly+'"')) -WorkingDirectory $application -WindowStyle Hidden -Environment $environmentValues -RedirectStandardOutput (Join-Path $destination "$stamp-stdout.log") -RedirectStandardError (Join-Path $destination "$stamp-stderr.log") -PassThru
        $record = @{ProcessId=$process.Id;StartedUtc=[DateTime]::UtcNow.ToString('o');Environment='qa';Role=$role.Name;Url=$url;Assembly=$assembly;HostSha256=$hostHash;Candidate=$CandidateVersion;SourceCommit=$sourceCommit;VerifiedModules=$verifiedModules;Assets=$assetHashes}
        $record | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $recordPath
    }
    $ready = $false
    for ($attempt=0; $attempt -lt 120; $attempt++) {
        if (-not (Get-Process -Id $record.ProcessId -ErrorAction SilentlyContinue)) { throw "QA host exited: $($role.Name). Inspect its retained logs." }
        try { if ((Invoke-WebRequest -Uri ($url+$role.Health) -TimeoutSec 2).StatusCode -eq 200) { $ready=$true; break } } catch { }
        Start-Sleep -Milliseconds 250
    }
    if (-not $ready) { throw "QA host was not ready: $($role.Name)." }
    $manifest += $record
    Write-Output "Verified QA $($role.Name): $url$($role.Health); candidate $CandidateVersion; package assembly hashes match."
}
$manifest | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $root 'deployment-manifest.json')
