# PhoebeChubby & Nuonuo VRM Mod for PEAK | 《PEAK》菲比啾比 & 弗糯糯 VRM 模组

Standalone BepInEx 5 mod that replaces your PEAK scout character with **PhoebeChubby (`菲比啾比.vrm`)** or **Nuonuo (`糯糯.vrm`)**, switchable live inside the `F9` menu with English & 简体中文 UI and per-player Photon multiplayer sync.

## Controls (In-Game Hotkeys) | 游戏内快捷键
| Key | Action | 功能 |
|-----|--------|------|
| `F8` | Toggle VRM Character ON / OFF | 开启 / 关闭 VRM 角色模型 |
| `F7` | Cycle facial expressions | 切换面部表情 |
| `F9` | Open live tuning menu (switch Phoebe / Nuonuo, switch EN / 中文, scale, brightness, outlines, first-person & multiplayer options) | 打开设置菜单（切换菲比 / 糯糯、切换语言、调整缩放/亮度/描边等） |

## Rebuilding | 重新编译
Run `PeakMod\build.ps1 -Install` in PowerShell to recompile `PhoebeChubbyPeakMod.dll` and copy the DLL + all `.vrm` models to PEAK's `BepInEx\plugins\PhoebeChubbyPeakMod\` folder.
Run `PeakMod\pack.ps1` to generate updated drag-and-drop zips in `Release/`.

## Credits | 鸣谢
- **3D Model (`菲比啾比.vrm`)**: **木子恶魔 (MZEM)** — [Aplaybox](https://www.aplaybox.com/details/model/sh7esAXBQxR2) (VRM 1.0 License: `personalNonProfit`, credit required).
- **3D Model (`糯糯.vrm` / `弗糯糯`)**: **木子恶魔 (MZEM)** — [Aplaybox](https://www.aplaybox.com/details/model/83f7B0XUcmoq) (VRM 1.0 License: `personalNonProfit`, credit required).
- **Mod Development**: **Melon1155**
- **Game**: **PEAK** by **Aggro Crab** & **Landfall Games**
- **Frameworks**: **BepInEx 5**, **Harmony**, **VRM 1.0 / glTF 2.0**
