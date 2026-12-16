<#
.SYNOPSIS
Stops only the recorded QA candidate hosts while retaining Athena data, review history and deployment evidence.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+-[A-Za-z0-9.]+$')][string]$CandidateVersion,
    [string]$FeatureRoot='C:\elysium\Features\Active\KnOwl-Reviews'
)
$ErrorActionPreference = 'Stop'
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
