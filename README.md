# PhoebeChubby & Nuonuo VRM Character Mod for PEAK | 《PEAK》菲比啾比 & 弗糯糯 VRM 角色模组

[English](#english) | [简体中文](#简体中文)

---

## English

A standalone BepInEx 5 mod for **PEAK** that lets you play as **PhoebeChubby (`菲比啾比.vrm`)** or **Nuonuo (`糯糯.vrm`)** — switchable anytime in the `F9` menu!

### Features
- **Multi-Character Switching (`F9`)**: Switch between **Phoebe (菲比啾比)** and **Nuonuo (弗糯糯)** live in-game (or drop any extra `.vrm` file into the plugin folder).
- **English / 简体中文 UI**: Switch menu language anytime inside the `F9` panel (auto-detects Chinese system language by default).
- **Per-Player Multiplayer Sync**: Friends who install this mod automatically see whichever character AND manual facial expression (`F7`) you choose in real time (e.g., you play as Phoebe while your friend plays as Nuonuo!).
- **3D Character Voice Audio (Phoebe & Nuonuo)**: Plays ambient idle/moving voice lines (`phoebe*` / `nuonuo*`) and Wilhelm-style echoing falling screams (`phoeba*` / `nuonuo_fall*`) when dropping from height — synced in 3D proximity audio for nearby friends!
- **Built-in VRM 1.0 / glTF 2.0 Loader**: Auto-calibrated bone retargeting, crisp anime Toon shading, MToon ink outlines, spring-bone hair/ribbon physics, auto-blink + voice chat lip-sync + facial expressions (`菲八`, `star eyes`, etc.), clean first-person arms & legs (full character visible in mirrors), and Passport preview.

### Quick Install for Friends (Drag & Drop)
Grab a zip from the GitHub Releases page:
- **Fresh vanilla PEAK (no BepInEx yet)**: Use `PhoebeChubbyPeakMod_AllInOne_DragIntoPEAK.zip` — extract all contents directly into your `PEAK` folder (next to `PEAK.exe`).
- **Already have BepInEx 5**: Use `PhoebeChubbyPeakMod_ModOnly_DragIntoPEAK.zip` — drag the `BepInEx` folder into your `PEAK` folder and merge.

Pre-tuned settings (`ModelScale = 2.0`, `ModelBrightness = 0.5`, `OutlineThickness = 1.0`, MToon outlines, crisp Toon shading, and multiplayer sync) are pre-included!

### In-Game Hotkeys
| Key | Action |
|-----|--------|
| `F8` | Toggle VRM Character ON / OFF |
| `F7` | Cycle facial expressions (Phoebe: `Auto`, `菲八`, `happy`, `angry`, `sad`, `relaxed`, `surprised`; Nuonuo: `Auto`, `star eyes`, `happy`, `angry`) |
| `F9` | Open live menu (switch Phoebe / Nuonuo, switch English / 简体中文, scale, brightness, outlines, first-person & multiplayer toggles) |

### Repository Structure
- `PeakMod/src/` — C# source code (`Plugin.cs`, `VrmLoader.cs`, `VrmAvatarController.cs`, `VrmSpringBoneSolver.cs`, `VrmExpressionController.cs`, `VrmAudioManager.cs`)
- `PeakMod/build.ps1` — Compiles `PhoebeChubbyPeakMod.dll` directly against PEAK's Managed assemblies using Windows `csc.exe` (no extra SDK required)
- `PeakMod/pack.ps1` — Packages the drag-and-drop zips into `Release/` (not committed; upload them to GitHub Releases) using the default config in `PeakMod/config/`
- `VRM/` — Source VRM 1.0 avatars (`菲比啾比.vrm`, `糯糯.vrm`)
- `audio_phoebe/` — Phoebe voice audio clips (`phoebe*` idle/moving, `phoeba*` falling)
- `audio_nuonuo/` — Nuonuo voice audio clips (`nuonuo*` idle/moving, `nuonuo_fall*` falling)

---

## 简体中文

一款适用于联机攀登游戏 **《PEAK》** 的独立 BepInEx 5 角色模组，让你可以在游戏中化身 **菲比啾比 (`菲比啾比.vrm`)** 或 **弗糯糯 (`糯糯.vrm`)**，并可在 **`F9`** 菜单中随时一键切换！

### 主要特性
- **多角色实时切换 (`F9`)**：支持在游戏内随时切换 **菲比啾比 (Phoebe)** 与 **弗糯糯 (Nuonuo)**（也可直接将其他 `.vrm` 模型放入插件目录自动识别）。
- **内置中英文双语界面**：`F9` 菜单顶部可直接切换 **简体中文 / English**（默认自动适配中文系统）。
- **多人联机独立同步**：同房间内安装了本模组的好友可实时互相看到各自选择的角色与手动表情（`F7`）（例如你选菲比、好友选糯糯，双方画面均可正常独立显示！）。
- **菲比 & 糯糯 3D 角色语音**：待机/移动时随机播放角色语音（`phoebe*` / `nuonuo*`），从高处坠落时专属播放带山谷回声与俯冲音高拉伸的坠落语音（`phoeba*` / `nuonuo_fall*`），并支持联机 3D 近距离空间同步！
- **内置 VRM 1.0 / glTF 2.0 解析器**：自动骨骼重定向、清爽二次元平涂着色、MToon 描边、头发/飘带物理动骨、自动眨眼 + 语音口型同步 + 自定义表情（`菲八`、`星星眼` 等）、第一人称干净显示手臂与双腿（镜子中可完整显示全身与头部），并支持护照预览界面。

### 好友一键安装教程（直接拖入即可）
在 GitHub Releases 页面下载对应压缩包：
- **原版游戏（尚未安装 BepInEx）**：下载 `PhoebeChubbyPeakMod_AllInOne_DragIntoPEAK.zip`，将压缩包内全部文件直接解压并拖入 `PEAK` 游戏根目录（与 `PEAK.exe` 同级）。
- **已安装 BepInEx 5**：下载 `PhoebeChubbyPeakMod_ModOnly_DragIntoPEAK.zip`，将压缩包内的 `BepInEx` 文件夹拖入 `PEAK` 游戏根目录并选择合并即可。

默认已附带调校好的最佳参数（缩放 `2.0`、亮度 `0.5`、描边粗细 `1.0`、MToon 描边、二次元平涂着色、多人联机同步），开箱即用！

### 游戏内快捷键
| 按键 | 功能 |
|------|------|
| `F8` | 开启 / 关闭 VRM 角色模型 |
| `F7` | 切换面部表情（菲比：`自动`、`菲八`、`开心`、`生气`、`难过`、`放松`、`惊讶`；糯糯：`自动`、`星星眼`、`开心`、`生气`） |
| `F9` | 打开实时设置菜单（切换菲比 / 糯糯、切换中文 / English、调整缩放/亮度/描边、第一人称及联机选项） |

---

## Credits & Attribution | 鸣谢与版权声明
- **3D Model — PhoebeChubby (`菲比啾比.vrm`)**: Created by **木子恶魔 (MZEM)**
  - Official model page / 模型发布页: https://www.aplaybox.com/details/model/sh7esAXBQxR2
  - Original character **Phoebe (菲比)** from *Wuthering Waves (鸣潮)* by **Kuro Games (库洛游戏)**.
- **3D Model — Nuonuo (`糯糯.vrm` / `弗糯糯`)**: Created by **木子恶魔 (MZEM)**
  - Official model page / 模型发布页: https://www.aplaybox.com/details/model/83f7B0XUcmoq
  - Original character from *Wuthering Waves (鸣潮)* by **Kuro Games (库洛游戏)**.
- Both VRM models are licensed under the [VRM 1.0 License](https://vrm.dev/licenses/1.0/) (`personalNonProfit`, credit required, modification prohibited, redistribution disallowed without author permission).
- **Mod Development / 模组开发**: **Melon1155**
- **Game / 游戏**: **PEAK** by **Aggro Crab** & **Landfall Games**
- **Modding Frameworks & Specifications / 框架与规范**:
  - [BepInEx 5](https://github.com/BepInEx/BepInEx) & [Harmony](https://github.com/pardeike/Harmony)
  - [VRM 1.0 Specification](https://vrm.dev/) (VRM Consortium) & [glTF 2.0](https://www.khronos.org/gltf/) (Khronos Group)

## License | 开源协议
- **Mod Source Code & Scripts (`PeakMod/`)**: Licensed under the [MIT License](LICENSE).
- **3D Model Assets (`菲比啾比` & `糯糯` VRM / FBX / Textures)**: Not covered by the MIT License; all rights remain with **木子恶魔 (MZEM)** under the [VRM 1.0 License](https://vrm.dev/licenses/1.0/) (`personalNonProfit`, credit required).
