<#
.SYNOPSIS
  Generates the legacy ASM baselines used by LegacyBaselineTests (T12).

.DESCRIPTION
  Builds the old CodeGen (NSW_LEGACY_DIR, read-only: its sources are copied to a temporary folder outside
  the repository so that neither the legacy folder nor this repository's Directory.Build.props are involved),
  then runs it on every tests/data/legacy/*.ngp (top level: the old tool files). Output, versioned:
  tests/data/legacy-asm/<example>.s. The output file name gives the label prefix, so the original names are kept.

  Requires the .NET 8 runtime (the old tool targets net8.0) and network access for the first restore (Magick.NET).

.EXAMPLE
  $env:NSW_LEGACY_DIR = 'C:\GitProjects\NeoSpritesWorkshop\NeoGeoExtract'
  ./tests/NeoGeo.Core.Tests/Export/generate-legacy-baselines.ps1
#>
param(
    [string]$LegacyDir = $env:NSW_LEGACY_DIR,
    [string]$ExamplesDir = (Join-Path $PSScriptRoot '..\..\data\legacy'),
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\..\data\legacy-asm')
)

$ErrorActionPreference = 'Stop'
if (-not $LegacyDir -or -not (Test-Path (Join-Path $LegacyDir 'CodeGen\CodeGen.csproj'))) { throw 'Set NSW_LEGACY_DIR to the NeoGeoExtract folder.' }
if (-not $ExamplesDir -or -not (Test-Path $ExamplesDir)) { throw "Legacy .ngp examples not found in $ExamplesDir." }

$build = Join-Path ([System.IO.Path]::GetTempPath()) 'nsw-legacy-codegen'
if (Test-Path $build) { Remove-Item -Recurse -Force $build }
foreach ($project in 'CodeGen', 'SpriteExtractor') {
    $source = Join-Path $LegacyDir $project
    Get-ChildItem -Path $source -Recurse -File |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
        ForEach-Object {
            $target = Join-Path $build ($project + $_.FullName.Substring($source.Length))
            New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
            Copy-Item $_.FullName $target
        }
}

dotnet build (Join-Path $build 'CodeGen\CodeGen.csproj') -c Release -nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Build of the old CodeGen failed.' }
$codegen = Join-Path $build 'CodeGen\bin\Release\net8.0\CodeGen.dll'

New-Item -ItemType Directory -Force $OutputDir | Out-Null
foreach ($example in Get-ChildItem -Path $ExamplesDir -Filter '*.ngp') {
    $output = Join-Path $OutputDir ($example.BaseName + '.s')
    dotnet $codegen $example.FullName $output
    if ($LASTEXITCODE -ne 0) { throw "codegen failed on $($example.Name)" }
    Write-Host "$($example.Name) -> $output"
}
