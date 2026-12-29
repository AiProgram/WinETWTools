[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

& dotnet build (Join-Path $root 'EtwMarker.slnx') -c $Configuration --nologo
exit $LASTEXITCODE
