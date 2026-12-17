<#
.SYNOPSIS
Starts versioned loopback development hosts against existing shared Elysium Athena storage.
#>
[CmdletBinding()]
param(
    [string]$FeatureRoot = 'C:\elysium\Features\Active\KnOwl-UI-Zoorce-Migration',
    [ValidateSet('All','control-plane','runtime')][string]$SelectedRole = 'All'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$root = Join-Path $FeatureRoot 'artifacts\visual-corrections\development'
New-Item -ItemType Directory -Path $root -Force | Out-Null
$settings = @{}
Get-Content -LiteralPath 'C:\elysium\infrastructure\dev\.env' | ForEach-Object {
    if ($_ -match '^([^#=]+)=(.*)$') { $settings[$matches[1]] = $matches[2] }
}
foreach ($role in @(
    @{Name='control-plane';Project='KnOwl.ControlPlaneHost.Sample';Port=5186},
    @{Name='runtime';Project='KnOwl.RuntimeHost.Sample';Port=5187}
) | Where-Object { $SelectedRole -eq 'All' -or $_.Name -eq $SelectedRole }) {
    $recordPath = Join-Path $root "$($role.Name)-process.json"
    $old = $null
    if (Test-Path -LiteralPath $recordPath) {
        $old = Get-Content -LiteralPath $recordPath | ConvertFrom-Json
        $process = Get-CimInstance Win32_Process -Filter "ProcessId=$($old.ProcessId)"
        if ($process) {
            if (-not $process.CommandLine.Contains($old.Assembly)) { throw 'Development process ownership changed.' }
            Stop-Process -Id $old.ProcessId
            Wait-Process -Id $old.ProcessId -Timeout 10 -ErrorAction SilentlyContinue
        }
    }
    for ($attempt = 0; $attempt -lt 20; $attempt++) {
        $listeners = @(Get-NetTCPConnection -State Listen -LocalPort $role.Port -ErrorAction SilentlyContinue)
        if ($listeners.Count -eq 0) { break }
        if (-not $old -or @($listeners | Where-Object OwningProcess -ne $old.ProcessId).Count -gt 0) { throw 'Development port is owned by another process.' }
        if ($attempt -eq 19) { throw 'The owned development listener did not release its port.' }
        Start-Sleep -Milliseconds 100
    }
    $stamp = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ')
    $destination = Join-Path $root "$($role.Name)-$stamp"
    $project = Join-Path $repo "samples\$($role.Project)\$($role.Project).csproj"
    & dotnet publish $project -c Release -f net10.0 --no-build --no-restore -o $destination -v quiet *> (Join-Path $root "$($role.Name)-$stamp-publish.log")
    if ($LASTEXITCODE -ne 0) { throw 'Build the current source before development publication; inspect the retained publish log.' }
    $assembly = Join-Path $destination "$($role.Project).dll"
    $environmentValues = @{ASPNETCORE_ENVIRONMENT='Development';ASPNETCORE_URLS="http://127.0.0.1:$($role.Port)";EntraId__TenantId='';EntraId__ClientId='';EntraId__ClientSecret=''}
    if ($role.Name -eq 'control-plane') {
        $environmentValues.ConnectionStrings__KnOwlDb = "Server=127.0.0.1,14335;Database=Athena;User Id=athena;Password=$($settings.SQL_ATHENA_PASSWORD);Encrypt=True;TrustServerCertificate=True"
    } else {
        $environmentValues.ConnectionStrings__KnOwlRuntimeDb = "Server=127.0.0.1,14335;Database=Athena;User Id=athena_runtime;Password=$($settings.SQL_RUNTIME_PASSWORD);Encrypt=True;TrustServerCertificate=True"
        $environmentValues.RuntimeStorage__Schema='knowl_runtime'
    }
    $process = Start-Process -FilePath 'dotnet' -ArgumentList @('exec',('"'+$assembly+'"')) -WorkingDirectory $destination -WindowStyle Hidden -Environment $environmentValues -RedirectStandardOutput (Join-Path $root "$($role.Name)-$stamp-stdout.log") -RedirectStandardError (Join-Path $root "$($role.Name)-$stamp-stderr.log") -PassThru
    @{ProcessId=$process.Id;Assembly=$assembly;Url=$environmentValues.ASPNETCORE_URLS;Environment='dev';StartedUtc=[DateTime]::UtcNow.ToString('o');SourceCommit=(& git -C $repo rev-parse HEAD);WorkingTreeChanges=[bool](& git -C $repo status --porcelain)} | ConvertTo-Json | Set-Content -LiteralPath $recordPath
    $health = if ($role.Name -eq 'control-plane') { '/contracts/reviews' } else { '/ControlPlanes' }
    $ready = $false
    for ($attempt = 0; $attempt -lt 80; $attempt++) {
        if (-not (Get-Process -Id $process.Id -ErrorAction SilentlyContinue)) { throw 'Development host exited; inspect its retained logs.' }
        try { if ((Invoke-WebRequest -Uri ($environmentValues.ASPNETCORE_URLS + $health) -TimeoutSec 2).StatusCode -eq 200) { $ready = $true; break } } catch { }
        Start-Sleep -Milliseconds 250
    }
    if (-not $ready) { throw 'Development host did not become healthy; inspect its retained logs.' }
    Write-Output "Started shared dev $($role.Name): $($environmentValues.ASPNETCORE_URLS), process $($process.Id)."
}
