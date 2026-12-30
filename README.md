# PhoebeChubby VRM Character Mod for PEAK

A standalone BepInEx 5 mod for **PEAK** that lets you play as **PhoebeChubby (`菲比啾比.vrm`)** — featuring a built-in glTF 2.0 / VRM 1.0 loader, auto-calibrated bone retargeting, MToon ink outlines, spring-bone hair/ribbon physics, facial expressions & voice lip-sync, hands-on-hips idle pose, clean first-person arms & legs, Passport preview, and Photon multiplayer sync.

## Quick Install for Friends (Drag & Drop)
Grab a zip from [`Release/`](Release/) (or the GitHub Releases page):
- **Fresh vanilla PEAK (no BepInEx yet)**: Use `PhoebeChubbyPeakMod_AllInOne_DragIntoPEAK.zip` — extract all contents directly into your `PEAK` folder (next to `PEAK.exe`).
- **Already have BepInEx 5**: Use `PhoebeChubbyPeakMod_ModOnly_DragIntoPEAK.zip` — drag the `BepInEx` folder into your `PEAK` folder and merge.

Your tuned settings (`ModelScale = 2.2`, `ModelBrightness = 0.5`, `OutlineThickness = 1`, crisp anime Toon shading, MToon outlines, hands-on-hips idle pose, and multiplayer sync) are pre-included!

## In-Game Hotkeys
| Key | Action |
|-----|--------|
| `F8` | Toggle Phoebe VRM ON / OFF |
| `F7` | Cycle facial expressions (`Auto`, `菲八`, `happy`, `angry`, `sad`, `relaxed`, `surprised`) |
| `F9` | Open live tuning menu (scale, brightness, outlines, first-person & multiplayer toggles) |

## Repository Structure
- `PeakMod/src/` — C# source code (`Plugin.cs`, `VrmLoader.cs`, `VrmAvatarController.cs`, `VrmSpringBoneSolver.cs`, `VrmExpressionController.cs`)
- `PeakMod/build.ps1` — Compiles `PhoebeChubbyPeakMod.dll` directly against PEAK's Managed assemblies using Windows `csc.exe` (no extra SDK required)
- `PeakMod/pack.ps1` — Packages the drag-and-drop zips into `Release/`
- `VRM/菲比啾比.vrm` — Source VRM 1.0 avatar
- `Release/` — Pre-built drag-and-drop packages ready to share with friends
