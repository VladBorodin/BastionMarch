# Compatibility entry point. The project under development is never opened by the runner.
[CmdletBinding()]
param(
    [string]$UnityExecutable,
    [string]$TestFilter,
    [ValidateRange(1,2147483647)][int]$ExpectedCount,
    [string]$BaselineDirectory,
    [string]$RenameMap
)

$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Run-UnityTests.ps1') -Platform EditMode @PSBoundParameters
