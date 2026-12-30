# PhoebeChubby VRM Mod for PEAK

Standalone BepInEx 5 mod that replaces your PEAK scout character with the **菲比啾比.vrm** (VRM 1.0) avatar—complete with bind-pose auto-calibrated bone retargeting, spring-bone hair/ribbon physics, facial expressions & voice lip-sync, first-person handling, Passport preview support, and Photon multiplayer sync.

## Features
- **Zero external dependencies**: Built-in glTF 2.0 / VRM 1.0 (and VRM 0.x) loader using PEAK's bundled URP shaders and `Newtonsoft.Json`.
- **Auto-calibrated bone retargeting**: Reads PEAK's `SkinnedMeshRenderer` bindposes to avoid bone-axis twist and automatically aligns rest poses (A-pose/T-pose) and character height.
- **VRM 1.0 Spring Bones**: Simulates all 12 hair/ribbon chains with sphere/capsule colliders and warp-safe reset.
- **Expressions & Voice Lip-Sync**: Auto-blinking, voice chat lip-sync via PEAK's `AnimatedMouth`, automatic reactions (dead/passed out/ragdolled), plus manual expression cycling (including the custom `菲八` expression).
- **First-Person Friendly**: Head/hair/hat render as `ShadowsOnly` in first-person view so they cast shadows without blocking your camera; body visibility in first-person is toggleable.
- **Multiplayer Sync**: Friends who also install this mod will see your Phoebe VRM and manual expressions via Photon custom properties.

## Controls (In-Game Hotkeys)
| Key | Action |
|-----|--------|
| `F6` | Toggle VRM model ON / OFF |
| `F7` | Cycle facial expressions (`Auto` → `菲八` → `happy` → `angry` → `sad` → `relaxed` → `surprised`) |
| `F8` | Reload config & VRM model from disk |
| `F9` | Toggle first-person body visibility |

## Installation (For Yourself & Friends)
1. Install **BepInEx 5** for PEAK (`BepInExPack_PEAK`).
2. Copy the `PhoebeChubbyPeakMod` folder (containing `PhoebeChubbyPeakMod.dll` and `菲比啾比.vrm`) from `PeakMod/dist/BepInEx/plugins/` into `<PEAK>\BepInEx\plugins\`.
3. Launch PEAK!

## Configuration
After running PEAK once, edit `<PEAK>\BepInEx\config\com.nazhivka.phoebechubbyvrm.cfg` to adjust:
- `ModelScale` (default `1.0`)
- `VerticalOffset` (default `0.0`)
- `ShowBodyInFirstPerson` (default `true`)
- `EnableSpringBones` (default `true`)
- `EnableExpressions` (default `true`)
- `ApplyToPassportDummy` (default `true`)
- `EnableMultiplayerSync` (default `true`)
- `ModelFileName` (default `菲比啾比.vrm` — can be changed to any other `.vrm` file!)

## Rebuilding
Run `PeakMod\build.ps1` in PowerShell to recompile `PhoebeChubbyPeakMod.dll` and copy it to PEAK's `BepInEx\plugins` folder.

## Credits
- **3D Model (`菲比啾比.vrm`)**: **木子恶魔 (MZEM)** — [Aplaybox Model Page](https://www.aplaybox.com/details/model/sh7esAXBQxR2) (VRM 1.0 License: `personalNonProfit`, credit required). Character **Phoebe (菲比)** from *Wuthering Waves* by **Kuro Games**.
- **Mod Development**: **Melon1155**
- **Game**: **PEAK** by **Aggro Crab** & **Landfall Games**
- **Frameworks**: **BepInEx 5**, **Harmony**, **VRM 1.0 / glTF 2.0**

