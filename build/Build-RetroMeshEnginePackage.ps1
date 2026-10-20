[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",

    [string]$Version = "",

    [string]$OutputDir = "",

    [switch]$SkipTests,

    [switch]$NoRestore
)

$ErrorActionPreference = "Stop"

function Invoke-DotNet {
    param([string[]]$Arguments)

    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
$engineSolution = Join-Path $repoRoot "RetroMesh.Engine.slnx"
$engineProject = Join-Path $repoRoot "RetroMesh.Engine\RetroMesh.Engine.csproj"
$rendererProject = Join-Path $repoRoot "RetroMesh.Rendering.Direct3D11\RetroMesh.Rendering.Direct3D11.csproj"

if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot "artifacts\packages"
}

$outputDirectory = (New-Item -ItemType Directory -Force -Path $OutputDir).FullName
$buildArgs = @("build", $engineSolution, "-c", $Configuration)
if ($NoRestore) {
    $buildArgs += "--no-restore"
}
if (-not [string]::IsNullOrWhiteSpace($Version)) {
    $buildArgs += "-p:Version=$Version"
}

Invoke-DotNet -Arguments $buildArgs

if (-not $SkipTests) {
    Invoke-DotNet -Arguments @("test", $engineSolution, "-c", $Configuration, "--no-build")
}

foreach ($project in @($engineProject, $rendererProject)) {
    $packArgs = @("pack", $project, "-c", $Configuration, "--no-build", "-o", $outputDirectory)
    if (-not [string]::IsNullOrWhiteSpace($Version)) {
        $packArgs += "-p:Version=$Version"
    }
    Invoke-DotNet -Arguments $packArgs
}

$packages = Get-ChildItem -LiteralPath $outputDirectory -Filter "RetroMesh*.nupkg" -File |
    Sort-Object LastWriteTime, Name -Descending |
    Group-Object { $_.BaseName -replace '\.\d+\.\d+\.\d+.*$', '' } |
    ForEach-Object { $_.Group | Select-Object -First 1 }

Write-Host "RetroMesh package build completed."
Write-Host "Output directory: $outputDirectory"

foreach ($package in $packages) {
    Write-Host "  $($package.FullName)"
}
