<#
.SYNOPSIS
    Build and publish script for EchoPilot.

.DESCRIPTION
    Steps: environment check -> clean -> restore -> build -> publish -> zip.
    By default produces a framework-dependent win-x64 package (small; target machine needs .NET 10 runtime).
    Use -SelfContained for a self-contained package (larger; no .NET needed on target machine).

.PARAMETER Configuration
    Build configuration, default Release.

.PARAMETER Runtime
    Runtime identifier, default win-x64.

.PARAMETER SelfContained
    Produce a self-contained publish package.

.PARAMETER NoZip
    Do not create a zip archive after publishing.

.PARAMETER OutputRoot
    Output root folder, default release.

.EXAMPLE
    .\build_and_release.ps1
    Standard publish: release\EchoPilot-Release-win-x64-<timestamp>\ plus a zip.

.EXAMPLE
    .\build_and_release.ps1 -SelfContained
    Self-contained publish, runnable on machines without .NET installed.

.EXAMPLE
    .\build_and_release.ps1 -Configuration Debug -NoZip
    Debug publish without zip, for quick verification.
#>
[CmdletBinding()]
param(
    [ValidateSet("Release", "Debug")]
    [string] $Configuration = "Release",

    [string] $Runtime = "win-x64",

    [switch] $SelfContained,

    [switch] $NoZip,

    [string] $OutputRoot = "release"
)

$ErrorActionPreference = "Stop"

function Write-Step {
    param([string] $Message)
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Invoke-DotNet {
    param([string[]] $Arguments)
    Write-Host ("dotnet " + ($Arguments -join " ")) -ForegroundColor DarkGray
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet command failed with exit code $LASTEXITCODE"
    }
}

$root = $PSScriptRoot
$sln = Join-Path $root "EchoPilot.sln"
$project = Join-Path $root "EchoPilot\EchoPilot.csproj"

if (-not (Test-Path $sln)) { throw "Solution not found: $sln" }
if (-not (Test-Path $project)) { throw "Project not found: $project" }

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "dotnet not found. Please install .NET 10 SDK first."
}

Write-Step "Checking .NET SDK"
$sdkVersion = & dotnet --version
if ($LASTEXITCODE -ne 0) { throw "dotnet --version failed." }
Write-Host "SDK version: $sdkVersion"
if (-not $sdkVersion.StartsWith("10.")) {
    Write-Host "Warning: project targets net10.0-windows but SDK is not 10.x." -ForegroundColor Yellow
}

$stamp = Get-Date -Format "yyyyMMdd-HHmm"
$publishDir = Join-Path $root "$OutputRoot\EchoPilot-$Configuration-$Runtime-$stamp"

Write-Step "Cleaning previous build output"
Invoke-DotNet @("clean", $sln, "-c", $Configuration, "--verbosity", "quiet")

Write-Step "Restoring NuGet packages"
Invoke-DotNet @("restore", $sln, "--verbosity", "minimal")

Write-Step "Building solution ($Configuration)"
Invoke-DotNet @("build", $sln, "-c", $Configuration, "--no-restore", "--verbosity", "minimal")

Write-Step "Publishing to $publishDir"
$selfContainedValue = if ($SelfContained) { "true" } else { "false" }
Invoke-DotNet @(
    "publish", $project,
    "-c", $Configuration,
    "-r", $Runtime,
    "--self-contained", $selfContainedValue,
    "-o", $publishDir,
    "--verbosity", "minimal"
)

if (-not (Test-Path (Join-Path $publishDir "EchoPilot.exe"))) {
    throw "EchoPilot.exe missing in publish output. Check the publish log."
}

Write-Step "Publish output"
Get-ChildItem -Path $publishDir | Select-Object Name, Length | Format-Table -AutoSize

if (-not $NoZip) {
    Write-Step "Creating zip archive"
    $zipPath = "$publishDir.zip"
    if (Test-Path $zipPath) { Remove-Item -Path $zipPath -Force }
    Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -CompressionLevel Optimal
    Write-Host "Archive: $zipPath" -ForegroundColor Green
}

Write-Host ""
Write-Host "Build and publish finished." -ForegroundColor Green
Write-Host "Output: $publishDir" -ForegroundColor Green
