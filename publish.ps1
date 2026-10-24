<#
.SYNOPSIS
    Publishes Monitor Tool as a single self contained executable.

.DESCRIPTION
    The result is one .exe file that contains the .NET runtime and every
    assembly. It runs on any Windows PC without installing .NET first and
    without needing to know anything about the monitors in advance - the
    monitors are discovered at run time.

.PARAMETER Rid
    The runtime identifier to publish for. "win-x64" is the default,
    "win-arm64" and "win-x86" also work.

.EXAMPLE
    .\publish.ps1
    .\publish.ps1 -Rid win-arm64
    .\publish.ps1 -All
#>
[CmdletBinding()]
param(
    [string[]]$Rid = @('win-x64'),
    [string]$Configuration = 'Release',
    [string]$OutputRoot = 'dist',
    [switch]$All
)

$ErrorActionPreference = 'Stop'

if ($All) {
    $Rid = @('win-x64', 'win-arm64', 'win-x86')
}

$project = Join-Path $PSScriptRoot 'src\MonitorTool\MonitorTool.csproj'
$outputRoot = if ([System.IO.Path]::IsPathRooted($OutputRoot)) { $OutputRoot } else { Join-Path $PSScriptRoot $OutputRoot }

foreach ($runtimeId in $Rid) {
    $output = Join-Path $outputRoot $runtimeId

    Write-Host "==> publishing $runtimeId" -ForegroundColor Cyan

    dotnet publish $project `
        --configuration $Configuration `
        --runtime $runtimeId `
        --self-contained true `
        --output $output `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:PublishTrimmed=false `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -p:GenerateDocumentationFile=false

    if ($LASTEXITCODE -ne 0) {
        throw "publish for $runtimeId failed with exit code $LASTEXITCODE"
    }

    $exe = Join-Path $output 'MonitorTool.exe'
    if (-not (Test-Path $exe)) {
        throw "expected $exe was not produced"
    }

    $extra = Get-ChildItem $output -File | Where-Object { $_.Name -ne 'MonitorTool.exe' }
    if ($extra) {
        Write-Warning "unexpected files next to the executable: $($extra.Name -join ', ')"
    }

    $size = [Math]::Round((Get-Item $exe).Length / 1MB, 1)
    Write-Host "    $exe  ($size MB, single file)" -ForegroundColor Green
}

Write-Host "done" -ForegroundColor Cyan
