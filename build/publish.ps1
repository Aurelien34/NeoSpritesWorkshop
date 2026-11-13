<#
.SYNOPSIS
  Builds a self-contained NeoSprites Workshop package (no .NET needed on the target machine).

.DESCRIPTION
  Publishes the application and the neosprites CLI for one runtime identifier, adds the MAME plugin, the
  readme and the license, then archives the result:
    win-*   : <name>.zip
    osx-*   : <name>.zip containing NeoSpritesWorkshop.app (Info.plist, .icns, plugin in Contents/Resources)
    linux-* : <name>.tar.gz with a .desktop file and its installer
  Works with Windows PowerShell 5.1 and PowerShell 7 (Windows, macOS, Linux).
  Build each package on its own OS for correct file permissions (executable bits, macOS bundle).

.EXAMPLE
  ./build/publish.ps1                         # current platform, version from git describe
  ./build/publish.ps1 -Rid osx-arm64 -Version 1.2.0
#>
[CmdletBinding()]
param(
    # Runtime identifier: win-x64, win-arm64, osx-arm64, osx-x64, linux-x64. Default: the current platform.
    [string]$Rid,
    # Package version (e.g. 1.2.0). Default: from "git describe --tags" (v1.2.0 -> 1.2.0), else 0.0.0-dev.
    [string]$Version,
    # Output folder of the archives (staging in <Output>/staging).
    [string]$Output,
    # Disables ReadyToRun (faster build, slower start).
    [switch]$NoReadyToRun,
    # Keeps the staging folder only, without archive.
    [switch]$NoArchive
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3

$root = Split-Path -Parent $PSScriptRoot
if (-not $Output) { $Output = Join-Path $root 'artifacts' }
$onWindows = ($PSVersionTable.PSEdition -eq 'Desktop') -or $IsWindows
$onMacOS = (-not $onWindows) -and $IsMacOS

if (-not $Rid) {
    $arch = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
    if ($onWindows) { $os = 'win' } elseif ($onMacOS) { $os = 'osx' } else { $os = 'linux' }
    $Rid = "$os-$arch"
}
$platform = $Rid.Split('-')[0]
if ($platform -notin @('win', 'osx', 'linux')) { throw "Unsupported runtime identifier: $Rid" }

if (-not $Version) {
    $Version = '0.0.0-dev'
    try {
        $described = (& git -C $root describe --tags --match 'v[0-9]*' 2>$null)
        if ($LASTEXITCODE -eq 0 -and $described) { $Version = $described.Trim().Substring(1) }
    } catch { }
}
$Version = $Version.TrimStart('v')
if ($Version -notmatch '^(\d+)\.(\d+)\.(\d+)') { throw "Invalid version '$Version' (expected x.y.z[-suffix])" }
$shortVersion = $Matches[0]

$name = "NeoSpritesWorkshop-$Version-$Rid"
$staging = Join-Path (Join-Path $Output 'staging') $name
if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }
New-Item -ItemType Directory -Force $staging | Out-Null

$packaging = Join-Path $root 'src/NeoSpritesWorkshop.App/Packaging'
if ($platform -eq 'osx') {
    $contents = Join-Path $staging 'NeoSpritesWorkshop.app/Contents'
    $binDir = Join-Path $contents 'MacOS'
    $resources = Join-Path $contents 'Resources'
} else {
    $binDir = $staging
    $resources = $staging
}
New-Item -ItemType Directory -Force $binDir, $resources | Out-Null

# 1. Application and CLI, published into the same folder. Both are self-contained and share the runtime and
#    the NeoGeo.* assemblies. Trimming is off: two apps cannot share a trimmed runtime, and the app relies on
#    reflection (System.Text.Json without source generation, DI, view locator): see docs/plan/tasks/T28.
$readyToRun = if ($NoReadyToRun) { 'false' } else { 'true' }
foreach ($project in @('src/NeoSpritesWorkshop.App/NeoSpritesWorkshop.App.csproj', 'src/NeoGeo.Cli/NeoGeo.Cli.csproj')) {
    Write-Host "Publishing $project for $Rid ($Version)..."
    & dotnet publish (Join-Path $root $project) -c Release -r $Rid --self-contained true `
        -o $binDir "-p:Version=$Version" "-p:PublishReadyToRun=$readyToRun" -p:PublishTrimmed=false `
        -p:DebugType=none -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $project" }
}

# Native debug symbols shipped by the SkiaSharp and HarfBuzzSharp packages (about 100 MB) are not needed.
Get-ChildItem -Path $binDir -Filter '*.pdb' | Remove-Item -Force

# The codegen alias of the other platform is useless.
if ($platform -eq 'win') { $otherAlias = 'codegen' } else { $otherAlias = 'codegen.cmd' }
Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $binDir $otherAlias)

# 2. MAME plugin (found by MameLauncher.FindBundledPluginsDirectory).
$pluginTarget = Join-Path $resources 'plugins'
New-Item -ItemType Directory -Force $pluginTarget | Out-Null
Copy-Item -Recurse -Force (Join-Path $root 'mame/plugins/nsworkshop') $pluginTarget

# 3. License and readme, at the root of the package.
$license = Get-ChildItem -Path $root -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^(LICENSE|LICENCE|COPYING)(\.(txt|md))?$' } | Select-Object -First 1
if ($license) {
    Copy-Item $license.FullName (Join-Path $staging $license.Name)
    $licenseText = "See $($license.Name)."
} else {
    # Open question (T28): no license has been chosen for the project yet.
    Write-Warning 'No LICENSE file at the repository root: the package contains no license.'
    $licenseText = 'No license has been chosen yet: all rights reserved by the author.'
}
$readme = Get-Content -Raw (Join-Path $PSScriptRoot 'package/README.txt')
$readme = $readme.Replace('@VERSION@', $Version).Replace('@RID@', $Rid).Replace('@LICENSE@', $licenseText)
if ($platform -eq 'win') { $readme = $readme -replace "`r?`n", "`r`n" }
[System.IO.File]::WriteAllText((Join-Path $staging 'README.txt'), $readme)

# 4. Platform specifics.
switch ($platform) {
    'osx' {
        $plist = Get-Content -Raw (Join-Path $packaging 'macos/Info.plist')
        $plist = $plist.Replace('@VERSION@', $Version).Replace('@SHORT_VERSION@', $shortVersion)
        [System.IO.File]::WriteAllText((Join-Path $contents 'Info.plist'), $plist)
        Copy-Item (Join-Path $packaging 'icon.icns') (Join-Path $resources 'NeoSpritesWorkshop.icns')
    }
    'linux' {
        Copy-Item (Join-Path $packaging 'linux/NeoSpritesWorkshop.desktop') $staging
        Copy-Item (Join-Path $packaging 'linux/install-desktop-entry.sh') $staging
        Copy-Item (Join-Path $packaging 'icon.png') (Join-Path $staging 'NeoSpritesWorkshop.png')
    }
}

if (-not $onWindows) {
    foreach ($file in @('NeoSpritesWorkshop', 'neosprites', 'codegen', 'createdump')) {
        $path = Join-Path $binDir $file
        if (Test-Path $path) { & chmod +x $path }
    }
    if ($platform -eq 'linux') { & chmod +x (Join-Path $staging 'install-desktop-entry.sh') }
} elseif ($platform -ne 'win') {
    Write-Warning "Packaging $Rid on Windows: executable bits are not set; build it on its own OS for a release."
}

if ($NoArchive) {
    Write-Host "Package staged in $staging"
    return
}

# 5. Archive (the package folder is the archive root).
$parent = Split-Path -Parent $staging
if ($platform -eq 'linux') {
    $archive = Join-Path $Output "$name.tar.gz"
    if (Test-Path $archive) { Remove-Item -Force $archive }
    & tar -czf $archive -C $parent $name
    if ($LASTEXITCODE -ne 0) { throw 'tar failed' }
} else {
    $archive = Join-Path $Output "$name.zip"
    if (Test-Path $archive) { Remove-Item -Force $archive }
    if ($onMacOS) {
        # ditto keeps permissions, symbolic links and extended attributes (needed for a signed bundle).
        & ditto -c -k --sequesterRsrc --keepParent $staging $archive
        if ($LASTEXITCODE -ne 0) { throw 'ditto failed' }
    } else {
        # Entries are added one by one: Windows PowerShell 5.1 (.NET Framework) would write '\' separators.
        Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
        $zip = [System.IO.Compression.ZipFile]::Open($archive, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            $prefix = (Resolve-Path $parent).Path.TrimEnd('\', '/').Length + 1
            foreach ($file in Get-ChildItem -Path $staging -Recurse -File) {
                $entry = $file.FullName.Substring($prefix).Replace('\', '/')
                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $entry,
                    [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        } finally {
            $zip.Dispose()
        }
    }
}
Write-Host "Package written to $archive"
