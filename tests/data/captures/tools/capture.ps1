# Produces the golden captures (.nscap with SNAP) of tests/data/captures headless
# with MAME, at given emulated frames (reproducible), see
# docs/plan/reference/golden-corpus.md.
#
#   capture.ps1                      regenerates every scene of scenes.json
#                                    (tests/data/captures/<id>.nscap) and the
#                                    ROM layouts (layouts/<game>.json)
#   capture.ps1 -Only a,b            only these scene ids
#   capture.ps1 -Game mslug -Frames 600,1200 -OutDir C:\tmp\survey [-Inputs ...]
#                                    ad hoc captures (plugin file names), to
#                                    look for new scenes (-Trace: prints the
#                                    VRAM writes made during the display of
#                                    each captured frame, i.e. raster effects)
#
# MAME runs in a temporary folder with -noreadconfig, -noplugins and every
# writable folder (ini, cfg, nvram, snap, sta...) redirected there: nothing is
# written in the MAME folder. The capture code is the nsworkshop plugin's
# (mame/plugins/nsworkshop/capture.lua), required by tools/capture.lua.
param(
    [string]$MameExe = $(if ($env:NSW_MAME_DIR) { Join-Path $env:NSW_MAME_DIR "Mame.exe" } else { "C:\MameNew\Mame.exe" }),
    [string]$RomsDir = $(if ($env:NSW_ROMS_DIR) { $env:NSW_ROMS_DIR } else { "C:\MameNew\roms" }),
    [string[]]$Only = @(),
    [string]$Game = "",
    [string]$Frames = "",
    [string]$Inputs = "",
    [string]$OutDir = "",
    [switch]$Trace,
    [int]$TimeoutSeconds = 600
)

$ErrorActionPreference = "Stop"
$tools = $PSScriptRoot
$captures = Split-Path $tools
$repo = (Resolve-Path (Join-Path $captures "..\..\..")).Path
$plugins = Join-Path $repo "mame\plugins"
$lua = Join-Path $tools "capture.lua"

function Invoke-Mame([string]$game, [int[]]$frames, [string]$inputs, [string]$outDir) {
    $temp = Join-Path ([System.IO.Path]::GetTempPath()) ("nsw-golden-" + [guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Force $temp | Out-Null
    New-Item -ItemType Directory -Force $outDir | Out-Null
    try {
        $seconds = [int]([Math]::Ceiling(($frames | Measure-Object -Maximum).Maximum / 59.18)) + 30
        $mameArgs = @($game, "-noreadconfig", "-rompath", "`"$RomsDir`"",
            "-homepath", "`"$temp`"", "-inipath", "`"$temp`"",
            "-cfg_directory", "`"$temp\cfg`"", "-nvram_directory", "`"$temp\nvram`"",
            "-snapshot_directory", "`"$temp\snap`"", "-state_directory", "`"$temp\sta`"",
            "-diff_directory", "`"$temp\diff`"", "-input_directory", "`"$temp\inp`"",
            "-comment_directory", "`"$temp\comments`"", "-pluginspath", "`"$temp\plugins`"", "-noplugins",
            "-video", "none", "-sound", "none", "-nothrottle", "-skip_gameinfo",
            "-seconds_to_run", "$seconds", "-autoboot_script", "`"$lua`"")
        $env:NSW_PLUGINS_DIR = $plugins.Replace("\", "/")
        $env:NSW_CAPTURE_DIR = $outDir.Replace("\", "/")
        $env:NSW_CAPTURE_FRAMES = ($frames -join ",")
        $env:NSW_CAPTURE_INPUTS = $inputs
        $env:NSW_CAPTURE_TRACE = $(if ($Trace) { "1" } else { "" })
        $p = Start-Process -FilePath $MameExe -ArgumentList $mameArgs -WorkingDirectory $temp -PassThru -NoNewWindow `
            -RedirectStandardOutput "$temp\out.txt" -RedirectStandardError "$temp\err.txt"
        if (-not $p.WaitForExit($TimeoutSeconds * 1000)) {
            $p.Kill()
            throw "MAME timed out ($game)"
        }
        Get-Content "$temp\out.txt", "$temp\err.txt" | Where-Object { $_ -match "^nsw:|LUA ERROR|rror" } | Select-Object -Unique -First 20 | ForEach-Object { Write-Host "  $_" }
    }
    finally {
        Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue
    }
}

# ROM file list of a game (regions read by ZipRomSource), from -listxml: names,
# sizes, offsets and CRCs only (no ROM content).
function Write-Layout([string]$game) {
    $xmlText = & $MameExe $game -listxml -noreadconfig | Out-String
    [xml]$xml = $xmlText
    $machine = $xml.mame.machine | Where-Object { $_.name -eq $game } | Select-Object -First 1
    $roms = @()
    foreach ($rom in $machine.rom) {
        $region = $rom.region
        if ($region -match "(^|:)(sprites|fixed|fixedbios)$" -and $rom.crc) {
            $roms += [ordered]@{
                name   = $rom.name
                region = $region
                offset = [Convert]::ToInt64($rom.offset, 16)
                size   = [int64]$rom.size
                crc    = $rom.crc
            }
        }
    }
    $layout = [ordered]@{
        game    = $game
        cloneOf = $machine.cloneof
        bios    = "neogeo"
        roms    = $roms
    }
    $dir = Join-Path $captures "layouts"
    New-Item -ItemType Directory -Force $dir | Out-Null
    $json = $layout | ConvertTo-Json -Depth 4
    [System.IO.File]::WriteAllText((Join-Path $dir "$game.json"), $json + "`n")
}

if ($Game) {
    if (-not $OutDir) { throw "-OutDir is required with -Game" }
    Invoke-Mame $Game ([int[]]($Frames -split ",")) $Inputs $OutDir
    Write-Layout $Game
    Get-ChildItem $OutDir -Filter *.nscap | ForEach-Object { $_.FullName }
    exit 0
}

$scenes = Get-Content (Join-Path $captures "scenes.json") -Raw | ConvertFrom-Json
if ($Only.Count -gt 0) { $scenes = $scenes | Where-Object { $Only -contains $_.id } }
foreach ($group in ($scenes | Group-Object { "$($_.game)|$($_.inputs)" })) {
    $first = $group.Group[0]
    $tmpOut = Join-Path ([System.IO.Path]::GetTempPath()) ("nsw-golden-out-" + [guid]::NewGuid().ToString("N"))
    Write-Host "$($first.game): frames $(($group.Group | ForEach-Object { $_.frame }) -join ',')"
    Invoke-Mame $first.game ([int[]]($group.Group | ForEach-Object { $_.frame })) $first.inputs $tmpOut
    foreach ($scene in $group.Group) {
        $file = Get-ChildItem $tmpOut -Filter "$($scene.game)_*_$($scene.frame).nscap" | Select-Object -First 1
        if (-not $file) { throw "No capture for $($scene.id) (frame $($scene.frame))" }
        Move-Item -Force $file.FullName (Join-Path $captures "$($scene.id).nscap")
        Write-Host "  $($scene.id).nscap ($([int]((Get-Item (Join-Path $captures "$($scene.id).nscap")).Length / 1024)) KiB)"
    }
    Remove-Item -Recurse -Force $tmpOut -ErrorAction SilentlyContinue
    Write-Layout $first.game
}
