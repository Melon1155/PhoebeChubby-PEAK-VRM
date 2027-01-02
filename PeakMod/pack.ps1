param(
    [string]$PeakDir = $(if ($env:PEAK_DIR) { $env:PEAK_DIR } else { "D:\SteamLibrary\steamapps\common\PEAK" })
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
$vrmFiles = Get-ChildItem -Path $distPluginDir -Filter "*.vrm"
# Ship the repo's default config (PeakMod\config), not whatever is in your own game folder.
$cfgPath = Join-Path $scriptDir "config\com.nazhivka.peak.phoebechubby.cfg"

if (-not (Test-Path $dllPath)) { throw "Missing built DLL at $dllPath. Run build.ps1 first." }
if (-not $vrmFiles -or $vrmFiles.Count -eq 0) { throw "Missing VRM assets in $distPluginDir." }
if (-not (Test-Path $cfgPath)) { throw "Missing default config at $cfgPath." }

if (Test-Path $stageRoot) { Remove-Item -Recurse -Force $stageRoot }
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
New-Item -ItemType Directory -Force -Path $stageAll | Out-Null
New-Item -ItemType Directory -Force -Path $stageMod | Out-Null

$cfgLines = Get-Content -Path $cfgPath -Encoding UTF8
$cleanCfg = ($cfgLines -join "`r`n") + "`r`n"

$readmeAll = @"
PhoebeChubby & Nuonuo VRM Mod for PEAK (All-in-One Package)
《PEAK》菲比啾比 & 弗糯糯 VRM 角色模组（一键整合包）
==============================================================

HOW TO INSTALL (Works on a fresh vanilla PEAK install!):
1. Open Steam -> Right-click PEAK -> Manage -> Browse local files.
2. Drag and drop ALL files/folders from this zip (BepInEx, winhttp.dll,
   doorstop_config.ini, .doorstop_version) directly into the PEAK folder
   (the same folder that contains PEAK.exe).
   - If asked to replace/merge the BepInEx folder, click Yes / Merge.
3. Launch PEAK!

安装方法（适合未安装 BepInEx 的原版游戏）：
1. 打开 Steam -> 右键 PEAK -> 管理 -> 浏览本地文件。
2. 将本压缩包内的全部文件直接拖入 PEAK 游戏根目录（PEAK.exe 所在目录），
   如提示合并/替换 BepInEx 文件夹，选择“是/合并”。
3. 启动游戏！

IN-GAME HOTKEYS | 游戏内快捷键:
  F8  - Toggle VRM Character ON / OFF | 开启/关闭 VRM 模型
  F7  - Cycle facial expressions | 切换表情（菲八、星星眼等）
  F9  - Open menu: switch Phoebe / Nuonuo, switch English / 简体中文, scale, brightness, outlines & multiplayer sync
        打开菜单：切换菲比 / 糯糯、切换中文/英文、调节缩放/亮度/描边及联机选项

MULTIPLAYER | 联机同步:
  Friends who install this mod will see whichever character you pick
  (Phoebe or Nuonuo) in multiplayer lobbies in real time!
  同房间好友安装本模组后，可实时看到各自选择的角色（如你选菲比、好友选糯糯）！

CREDITS | 鸣谢:
  - 3D Model (菲比啾比.vrm): 木子恶魔 (MZEM)
    Source: https://www.aplaybox.com/details/model/sh7esAXBQxR2
  - 3D Model (糯糯.vrm / 弗糯糯): 木子恶魔 (MZEM)
    Source: https://www.aplaybox.com/details/model/83f7B0XUcmoq
    (VRM 1.0 License - personalNonProfit, credit required)
  - Characters from Wuthering Waves (鸣潮) by Kuro Games (库洛游戏)
  - Mod Code: Melon1155
  - Frameworks: BepInEx 5, Harmony, VRM 1.0 / glTF 2.0
  - Bundled BepInEx 5 is licensed under LGPL-2.1: https://github.com/BepInEx/BepInEx
  - Game: PEAK by Aggro Crab & Landfall Games
"@

$readmeMod = @"
PhoebeChubby & Nuonuo VRM Mod for PEAK (Mod-Only Package)
《PEAK》菲比啾比 & 弗糯糯 VRM 角色模组（纯 Mod 包，需已安装 BepInEx 5）
========================================================================

HOW TO INSTALL:
1. Open Steam -> Right-click PEAK -> Manage -> Browse local files.
2. Drag and drop the "BepInEx" folder from this zip directly into the PEAK folder
   (the same folder that contains PEAK.exe) and merge when prompted.
3. Launch PEAK!

安装方法（适合已安装 BepInEx 5 的玩家）：
1. 打开 Steam -> 右键 PEAK -> 管理 -> 浏览本地文件。
2. 将本压缩包内的 BepInEx 文件夹拖入 PEAK 游戏根目录并选择合并。
3. 启动游戏！

IN-GAME HOTKEYS | 游戏内快捷键:
  F8  - Toggle VRM Character ON / OFF | 开启/关闭 VRM 模型
  F7  - Cycle facial expressions | 切换表情（菲八、星星眼等）
  F9  - Open menu: switch Phoebe / Nuonuo, switch English / 简体中文, scale, brightness, outlines & multiplayer sync
        打开菜单：切换菲比 / 糯糯、切换中文/英文、调节缩放/亮度/描边及联机选项

CREDITS | 鸣谢:
  - 3D Model (菲比啾比.vrm): 木子恶魔 (MZEM)
    Source: https://www.aplaybox.com/details/model/sh7esAXBQxR2
  - 3D Model (糯糯.vrm / 弗糯糯): 木子恶魔 (MZEM)
    Source: https://www.aplaybox.com/details/model/83f7B0XUcmoq
    (VRM 1.0 License - personalNonProfit, credit required)
  - Characters from Wuthering Waves (鸣潮) by Kuro Games (库洛游戏)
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
    foreach ($vf in $vrmFiles) {
        Copy-Item -Force $vf.FullName (Join-Path $plugDir $vf.Name)
    }
    foreach ($audioFolder in @("audio_phoebe", "audio_nuonuo")) {
        $audioSrc = Join-Path $distPluginDir $audioFolder
        if (Test-Path $audioSrc) {
            Copy-Item -Recurse -Force $audioSrc (Join-Path $plugDir $audioFolder)
        }
    }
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
