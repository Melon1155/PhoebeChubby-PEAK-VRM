# PhoebeChubby VRM Character Mod for PEAK

A standalone BepInEx 5 mod for **PEAK** that lets you play as **PhoebeChubby (`菲比啾比.vrm`)** — featuring a built-in glTF 2.0 / VRM 1.0 loader, auto-calibrated bone retargeting, MToon ink outlines, spring-bone hair/ribbon physics, facial expressions & voice lip-sync, hands-on-hips idle pose, clean first-person arms & legs, Passport preview, and Photon multiplayer sync.

## Quick Install for Friends (Drag & Drop)
Grab a zip from [`Release/`](Release/) (or the GitHub Releases page):
- **Fresh vanilla PEAK (no BepInEx yet)**: Use `PhoebeChubbyPeakMod_AllInOne_DragIntoPEAK.zip` — extract all contents directly into your `PEAK` folder (next to `PEAK.exe`).
- **Already have BepInEx 5**: Use `PhoebeChubbyPeakMod_ModOnly_DragIntoPEAK.zip` — drag the `BepInEx` folder into your `PEAK` folder and merge.

Tuned settings (`ModelScale = 2.2`, `ModelBrightness = 0.5`, `OutlineThickness = 1`, crisp anime Toon shading, MToon outlines, hands-on-hips idle pose, and multiplayer sync) are pre-included!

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

## Credits & Attribution
- **3D Model (`菲比啾比` / PhoebeChubby VRM)**: Created by **木子恶魔 (MZEM)**
  - Official model page: https://www.aplaybox.com/details/model/sh7esAXBQxR2
  - Licensed under the [VRM 1.0 License](https://vrm.dev/licenses/1.0/) (`personalNonProfit`, credit required, modification prohibited, redistribution disallowed without author permission).
  - Original character **Phoebe (菲比)** from *Wuthering Waves (鸣潮)* by **Kuro Games**.
- **Mod Development**: **Melon1155**
- **Game**: **PEAK** by **Aggro Crab** & **Landfall Games**
- **Modding Frameworks & Specifications**:
  - [BepInEx 5](https://github.com/BepInEx/BepInEx) & [Harmony](https://github.com/pardeike/Harmony)
  - [VRM 1.0 Specification](https://vrm.dev/) (VRM Consortium) & [glTF 2.0](https://www.khronos.org/gltf/) (Khronos Group)

## License
- **Mod Source Code & Scripts (`PeakMod/`)**: Licensed under the [MIT License](LICENSE).
- **3D Model Assets (`菲比啾比` VRM / FBX / Textures)**: Not covered by the MIT License; all rights remain with **木子恶魔 (MZEM)** under the [VRM 1.0 License](https://vrm.dev/licenses/1.0/) (`personalNonProfit`, credit required).


