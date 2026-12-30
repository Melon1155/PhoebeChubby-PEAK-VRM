param(
    [string]$PeakDir = "D:\SteamLibrary\steamapps\common\PEAK"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$workspaceDir = Split-Path -Parent $scriptDir
$distPluginDir = Join-Path $scriptDir "dist\PhoebeChubbyPeakMod"
$releaseDir = Join-Path $workspaceDir "Release"
$stageRoot = Join-Path $releaseDir "_stage"
$stageAll = Join-Path $stageRoot "AllInOne"
$stageMod = Join-Path $stageRoot "ModOnly"

$dllPath = Join-Path $distPluginDir "PhoebeChubbyPeakMod.dll"
$vrmPath = Join-Path $distPluginDir "菲比啾比.vrm"
$cfgPath = Join-Path $PeakDir "BepInEx\config\com.nazhivka.peak.phoebechubby.cfg"

if (-not (Test-Path $dllPath)) { throw "Missing built DLL at $dllPath. Run build.ps1 first." }
if (-not (Test-Path $vrmPath)) { throw "Missing VRM asset at $vrmPath." }
if (-not (Test-Path $cfgPath)) { throw "Missing user config at $cfgPath." }

if (Test-Path $stageRoot) { Remove-Item -Recurse -Force $stageRoot }
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
New-Item -ItemType Directory -Force -Path $stageAll | Out-Null
New-Item -ItemType Directory -Force -Path $stageMod | Out-Null

# Clean obsolete key if present in user's config while keeping every real setting intact
$cfgLines = Get-Content -Path $cfgPath -Encoding UTF8 | Where-Object { $_ -notmatch '^\s*HideBodyInFirstPerson\s*=' }
$cleanCfg = ($cfgLines -join "`r`n") + "`r`n"

$readmeAll = @"
PhoebeChubby VRM Mod for PEAK (All-in-One Package)
==================================================

HOW TO INSTALL (Works on a fresh vanilla PEAK install!):
1. Open Steam -> Right-click PEAK -> Manage -> Browse local files.
2. Drag and drop ALL files/folders from this zip (BepInEx, winhttp.dll,
   doorstop_config.ini, .doorstop_version) directly into the PEAK folder
   (the same folder that contains PEAK.exe).
   - If asked to replace/merge the BepInEx folder, click Yes / Merge.
3. Launch PEAK!

IN-GAME HOTKEYS:
  F8  - Toggle Phoebe VRM ON / OFF
  F7  - Cycle facial expressions (Auto, 菲八, happy, angry, sad, relaxed, surprised)
  F9  - Open tuning menu (scale, brightness, outlines, first-person & multiplayer options)

MULTIPLAYER:
  Friends who also install this mod will automatically see your Phoebe VRM
  in multiplayer lobbies (and you will see theirs)!

CREDITS:
  - 3D Model (菲比啾比.vrm): 木子恶魔 (MZEM)
    Source: https://www.aplaybox.com/details/model/sh7esAXBQxR2
    (VRM 1.0 License - personal non-profit, credit required)
  - Character: Phoebe (菲比) from Wuthering Waves by Kuro Games
  - Mod Code: Melon1155
  - Frameworks: BepInEx 5, Harmony, VRM 1.0 / glTF 2.0
  - Game: PEAK by Aggro Crab & Landfall Games
"@

$readmeMod = @"
PhoebeChubby VRM Mod for PEAK (Mod-Only Package)
================================================
(Requires BepInEx 5 already installed in PEAK)

HOW TO INSTALL:
1. Open Steam -> Right-click PEAK -> Manage -> Browse local files.
2. Drag and drop the "BepInEx" folder from this zip directly into the PEAK folder
   (the same folder that contains PEAK.exe) and merge when prompted.
3. Launch PEAK!

IN-GAME HOTKEYS:
  F8  - Toggle Phoebe VRM ON / OFF
  F7  - Cycle facial expressions (Auto, 菲八, happy, angry, sad, relaxed, surprised)
  F9  - Open tuning menu (scale, brightness, outlines, first-person & multiplayer options)

CREDITS:
  - 3D Model (菲比啾比.vrm): 木子恶魔 (MZEM)
    Source: https://www.aplaybox.com/details/model/sh7esAXBQxR2
    (VRM 1.0 License - personal non-profit, credit required)
  - Character: Phoebe (菲比) from Wuthering Waves by Kuro Games
  - Mod Code: Melon1155
  - Frameworks: BepInEx 5, Harmony, VRM 1.0 / glTF 2.0
  - Game: PEAK by Aggro Crab & Landfall Games
"@

function Populate-ModFiles($targetRoot, $readmeText) {
    $plugDir = Join-Path $targetRoot "BepInEx\plugins\PhoebeChubbyPeakMod"
    $confDir = Join-Path $targetRoot "BepInEx\config"
    New-Item -ItemType Directory -Force -Path $plugDir | Out-Null
    New-Item -ItemType Directory -Force -Path $confDir | Out-Null

    Copy-Item -Force $dllPath (Join-Path $plugDir "PhoebeChubbyPeakMod.dll")
    Copy-Item -Force $vrmPath (Join-Path $plugDir "菲比啾比.vrm")
    [System.IO.File]::WriteAllText((Join-Path $confDir "com.nazhivka.peak.phoebechubby.cfg"), $cleanCfg, [System.Text.Encoding]::UTF8)
    [System.IO.File]::WriteAllText((Join-Path $targetRoot "README.txt"), $readmeText, [System.Text.Encoding]::UTF8)
}

# 1. Populate ModOnly
Populate-ModFiles $stageMod $readmeMod

# 2. Populate AllInOne (Mod + clean BepInEx 5 core & doorstop)
Populate-ModFiles $stageAll $readmeAll
foreach ($f in @("winhttp.dll", "doorstop_config.ini", ".doorstop_version")) {
    $src = Join-Path $PeakDir $f
    if (Test-Path $src) {
        Copy-Item -Force $src (Join-Path $stageAll $f)
    }
}
$coreTarget = Join-Path $stageAll "BepInEx\core"
New-Item -ItemType Directory -Force -Path $coreTarget | Out-Null
Copy-Item -Force (Join-Path $PeakDir "BepInEx\core\*") $coreTarget
$bepCfg = Join-Path $PeakDir "BepInEx\config\BepInEx.cfg"
if (Test-Path $bepCfg) {
    Copy-Item -Force $bepCfg (Join-Path $stageAll "BepInEx\config\BepInEx.cfg")
}

$zipAll = Join-Path $releaseDir "PhoebeChubbyPeakMod_AllInOne_DragIntoPEAK.zip"
$zipMod = Join-Path $releaseDir "PhoebeChubbyPeakMod_ModOnly_DragIntoPEAK.zip"

if (Test-Path $zipAll) { Remove-Item -Force $zipAll }
if (Test-Path $zipMod) { Remove-Item -Force $zipMod }

[System.IO.Compression.ZipFile]::CreateFromDirectory($stageAll, $zipAll, [System.IO.Compression.CompressionLevel]::Optimal, $false, [System.Text.Encoding]::UTF8)
[System.IO.Compression.ZipFile]::CreateFromDirectory($stageMod, $zipMod, [System.IO.Compression.CompressionLevel]::Optimal, $false, [System.Text.Encoding]::UTF8)

Remove-Item -Recurse -Force $stageRoot

Write-Host "Created: $zipAll ($([Math]::Round((Get-Item $zipAll).Length / 1MB, 2)) MB)"
Write-Host "Created: $zipMod ($([Math]::Round((Get-Item $zipMod).Length / 1MB, 2)) MB)"
