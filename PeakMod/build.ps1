param(
    [string]$PeakDir = $(if ($env:PEAK_DIR) { $env:PEAK_DIR } else { "D:\SteamLibrary\steamapps\common\PEAK" }),
    [switch]$Install
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$workspaceDir = Split-Path -Parent $scriptDir
$srcDir = Join-Path $scriptDir "src"
$distDir = Join-Path $scriptDir "dist\PhoebeChubbyPeakMod"

$managedDir = Join-Path $PeakDir "PEAK_Data\Managed"
if (-not (Test-Path $managedDir)) {
    throw "Could not find PEAK_Data\Managed under '$PeakDir'. Pass -PeakDir <your PEAK folder> or set the PEAK_DIR environment variable."
}

$bepCoreDir = Join-Path $PeakDir "BepInEx\core"
if (-not (Test-Path $bepCoreDir)) {
    throw "Could not find BepInEx\core under '$PeakDir'. Install BepInEx 5 for PEAK first."
}

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc"
}

New-Item -ItemType Directory -Force -Path $distDir | Out-Null
$outDll = Join-Path $distDir "PhoebeChubbyPeakMod.dll"

$refs = @(
    (Join-Path $managedDir "mscorlib.dll"),
    (Join-Path $managedDir "netstandard.dll"),
    (Join-Path $managedDir "System.dll"),
    (Join-Path $managedDir "System.Core.dll"),
    (Join-Path $bepCoreDir "BepInEx.dll"),
    (Join-Path $bepCoreDir "0Harmony.dll"),
    (Join-Path $managedDir "Assembly-CSharp.dll"),
    (Join-Path $managedDir "Zorro.Core.Runtime.dll"),
    (Join-Path $managedDir "Newtonsoft.Json.dll"),
    (Join-Path $managedDir "PhotonUnityNetworking.dll"),
    (Join-Path $managedDir "PhotonRealtime.dll"),
    (Join-Path $managedDir "Photon3Unity3D.dll"),
    (Join-Path $managedDir "Unity.InputSystem.dll"),
    (Join-Path $managedDir "UnityEngine.dll"),
    (Join-Path $managedDir "UnityEngine.CoreModule.dll"),
    (Join-Path $managedDir "UnityEngine.AnimationModule.dll"),
    (Join-Path $managedDir "UnityEngine.ImageConversionModule.dll"),
    (Join-Path $managedDir "UnityEngine.IMGUIModule.dll"),
    (Join-Path $managedDir "UnityEngine.TextRenderingModule.dll"),
    (Join-Path $managedDir "UnityEngine.PhysicsModule.dll"),
    (Join-Path $managedDir "UnityEngine.AudioModule.dll"),
    (Join-Path $managedDir "UnityEngine.UnityWebRequestModule.dll"),
    (Join-Path $managedDir "UnityEngine.UnityWebRequestAudioModule.dll")
)

$argsList = @(
    "/nologo",
    "/noconfig",
    "/nostdlib+",
    "/target:library",
    "/optimize+",
    "/utf8output",
    "/out:$outDll"
)

foreach ($r in $refs) {
    if (-not (Test-Path $r)) {
        throw "Missing reference assembly: $r"
    }
    $argsList += "/r:$r"
}

$sources = Get-ChildItem -Path $srcDir -Filter "*.cs" | ForEach-Object { $_.FullName }
$argsList += $sources

Write-Host "Compiling PhoebeChubbyPeakMod.dll..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$vrmDir = Join-Path $workspaceDir "VRM"
if (Test-Path $vrmDir) {
    $vrmFiles = Get-ChildItem -Path $vrmDir -Filter "*.vrm"
    foreach ($vf in $vrmFiles) {
        Copy-Item -Force $vf.FullName (Join-Path $distDir $vf.Name)
        Write-Host "Copied VRM asset '$($vf.Name)' to $distDir"
    }
}

foreach ($audioFolder in @("audio_phoebe", "audio_nuonuo")) {
    $audioSrc = Join-Path $workspaceDir $audioFolder
    if (Test-Path $audioSrc) {
        $audioDst = Join-Path $distDir $audioFolder
        if (Test-Path $audioDst) { Remove-Item -Recurse -Force $audioDst }
        New-Item -ItemType Directory -Force -Path $audioDst | Out-Null
        Get-ChildItem -Path $audioSrc -File | Where-Object { $_.Extension -match '^\.(mp3|wav|ogg)$' } | ForEach-Object {
            Copy-Item -Force $_.FullName (Join-Path $audioDst $_.Name)
        }
        Write-Host "Copied $audioFolder assets to $audioDst"
    }
}

Write-Host "Build succeeded: $outDll"

if ($Install) {
    $pluginTarget = Join-Path $PeakDir "BepInEx\plugins\PhoebeChubbyPeakMod"
    New-Item -ItemType Directory -Force -Path $pluginTarget | Out-Null
    Get-ChildItem -Path $distDir -File | ForEach-Object {
        Copy-Item -Force $_.FullName (Join-Path $pluginTarget $_.Name)
    }
    foreach ($audioFolder in @("audio_phoebe", "audio_nuonuo")) {
        $distAudio = Join-Path $distDir $audioFolder
        if (Test-Path $distAudio) {
            $targetAudio = Join-Path $pluginTarget $audioFolder
            if (Test-Path $targetAudio) { Remove-Item -Recurse -Force $targetAudio }
            Copy-Item -Recurse -Force $distAudio $targetAudio
        }
    }
    Write-Host "Installed mod to: $pluginTarget"
}
