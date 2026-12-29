[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    # 默认输出到仓库下的 dist\EtwMarker，可由调用方改成其他目录。
    [string]$Output = 'dist\EtwMarker',

    # 留空表示当前 SDK 架构；发布其他架构时使用 win-arm64 / win-x64。
    # 产物为框架依赖版，目标机器需要安装对应架构的 .NET 8（或更高）Desktop Runtime。
    [ValidateSet('', 'win-arm64', 'win-x64')]
    [string]$Runtime = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not [System.IO.Path]::IsPathRooted($Output)) {
    $Output = Join-Path $root $Output
}

$publishArguments = @(
    'publish', (Join-Path $root 'src\EtwMarker.App\EtwMarker.App.csproj'),
    '-c', $Configuration, '-o', $Output, '--nologo'
)
if ($Runtime.Length -gt 0) {
    $publishArguments += @('-r', $Runtime, '--self-contained', 'false')
}

& dotnet @publishArguments
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

# 让发布目录自带说明与默认 Provider 的 WPR 配置，便于整个目录拷走使用。
# README 中的相对路径为 scripts\EtwMarker.wprp，因此发布目录保持同样的结构。
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $Output -Force
$scriptOutput = Join-Path $Output 'scripts'
New-Item -ItemType Directory -Path $scriptOutput -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'scripts\EtwMarker.wprp') -Destination $scriptOutput -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $Output -Force
$docsOutput = Join-Path $Output 'docs\screenshots'
New-Item -ItemType Directory -Path $docsOutput -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'docs\screenshots\main.png') -Destination $docsOutput -Force
Copy-Item -LiteralPath (Join-Path $root 'docs\screenshots\settings.png') -Destination $docsOutput -Force
Write-Host "发布完成：$Output"
