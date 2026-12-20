<#
.SYNOPSIS
Promotes qualified KnOwl QA hosts as Docker containers using isolated KnOwl databases.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$CandidateVersion,[string]$FeatureRoot='C:\elysium\Features\Active\KnOwl-Test-Environments',[string]$InfrastructureRoot='C:\elysium\infrastructure')
& (Join-Path $PSScriptRoot 'Publish-DockerQa.ps1') -CandidateVersion $CandidateVersion -FeatureRoot $FeatureRoot -InfrastructureRoot $InfrastructureRoot
