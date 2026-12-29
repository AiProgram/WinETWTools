[CmdletBinding()]
param(
    # 可选：只运行名称包含该子串的测试，例如 -Filter Hotkey 或 -Filter ConfigurationStore。
    [string]$Filter = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$runArguments = @(
    'run',
    '--project', (Join-Path $root 'tests\EtwMarker.Tests\EtwMarker.Tests.csproj'),
    '-c', 'Release'
)
if ($Filter.Length -gt 0) {
    $runArguments += @('--', '--filter', $Filter)
}

& dotnet @runArguments
exit $LASTEXITCODE
