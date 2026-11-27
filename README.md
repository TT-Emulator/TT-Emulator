# TT 模拟器（RetroTool）

一个 Windows 上的多机种 libretro 前端：单文件 exe，双击即用，支持 **GBA / GB / GBC / NDS / 3DS**。

- 下载：见 [Releases](https://github.com/TT-Emulator/TT-Emulator/releases)（测试包已带核心，不含 BIOS/ROM）
- 源码：本仓库（不含核心 DLL、BIOS、ROM、存档，版权原因）
- 交接文档：`HANDOFF.md` 和 `handover/`

## 已接入机种

| 机种 | 核心 | 说明 |
|---|---|---|
| GBA | mGBA | 支持联机线、单卡下载（工具菜单） |
| GB / GBC | mGBA | DMG/CGB/SGB 模拟，调色板可调 |
| NDS | melonDS | 上下双屏，支持触摸、Slot-2 GBA 卡带 |
| 3DS | Azahar / Citra | 上下双屏、3D（红蓝）、动作感应、摄像头、麦克风 |

## 运行要求

- Windows 10 / 11 64 位
- .NET Framework 4.8（系统自带）
- 3DS 需要显卡支持 OpenGL

## 运行（测试包）

1. 解压 Release 里的 `TT-Emulator-test-*.zip`；
2. 双击 `RetroTool.exe`；
3. `文件 → 打开 ROM…`（Ctrl+O），或把 ROM 拖进窗口。

测试包已带 `cores\` 下三个核心，**不含** BIOS/3DS sysdata：

- GBA 开机画面：可选 `system\gba_bios.bin`
- NDS：可选 `system\bios7.bin`、`bios9.bin`、`firmware.bin`（缺了用 FreeBIOS）
- 3DS：部分游戏需要 `system\3ds\sysdata\`（放 Citra/Azahar 的 sysdata）

## 从源码构建

```powershell
# 需要 Visual Studio Build Tools 的 Roslyn csc（C# 6+）
# 默认路径：C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe
.\build.ps1
```

产物：`RetroTool.exe`。运行时把核心 DLL 放到 `cores\`：

```
cores\mgba_libretro.dll
cores\melonDS_libretro.dll
cores\azahar_libretro.dll
```

## 功能

- 缩放：整数倍 / 等比 / 拉伸，F2 切换；F11 全屏
- 即时存档：Ctrl+F1~F12 存，Shift+F1~F12 读；存档管理器可看快照/备注
- 变速 10%~200%、单帧步进（下一帧）、倒带（GBA/GB；NDS 状态太大暂不支持）
- NDS/3DS 上下双屏：单窗口、分离式（真机转轴 88px / 3DS 56px）、双窗口（下屏可拖到触摸显示器）
- 背景图：没载入游戏时显示自定义图片，窗口按图片比例自适应
- 设置窗口：左侧图标导航，按机种分页；提示改成 `?` 按钮
- 按键：每个机种独立键盘键 + 手柄映射；系统键位（快进/暂停/全屏/单帧/倒带）共用
- 手柄：Xbox 兼容（XInput），摇杆→十字键有死区和方向占优判断；3DS 原生圆盘摇杆
- 3DS 动作感应：键盘模拟俯/仰/左转动/右转动/左滚动/右滚动，可锁定姿态；速度可调
- 工具：CIA 转 CCI、3DS ROM 解密、GBA 联机、游侠修改（内存搜索/金手指）

## 默认快捷键

| 功能 | 键 |
|---|---|
| 打开 ROM | Ctrl+O |
| 设置 | F1 |
| 切换缩放 | F2 |
| 全屏 | F11 |
| 暂停/继续 | Esc |
| 快进（按住） | Tab |
| 下一帧（单帧步进） | F4 |
| 倒带（按住） | Backspace |
| 上一帧（倒带步进） | Shift+Backspace |
| 游侠修改 | F3 |
| 存档 / 读档 | Ctrl+F1~F12 / Shift+F1~F12 |

游戏键默认：方向键、A=X、B=Z、X=U、Y=I、L=A、R=S、Start=Enter、Select=右Shift。
每台掌机可在 `设置 → 按键设置` 单独改；3DS 页额外有摇杆模拟方向、6 轴动作感应和姿态锁定键。

## 配置文件与存档

- 配置：程序目录 `config\settings.txt`、`keys-<机种>.txt`、`gamepad-<机种>.txt`
- 存档：程序目录 `saves\Native\<机种>\...`
- 测试版所有数据都在程序目录内，绿色免安装；拷贝整个文件夹即可迁移。

## 已知限制

- 3DS 3D 只支持红蓝眼镜（anaglyph）；频闪/快门眼镜不支持
- 3DS 没有内置 Mii 模拟，马车 7 等游戏可能卡在“Mii 工作室没有 Mii”提示
- NDS 倒带暂不支持（状态约 6.5 MB/次）；即时存档可用
- 只接入了 GBA/GB/GBC/NDS/3DS；MSX/FC/SFC/MD/PCE/SS/PS/PSP/PSV 等在规划中
- 核心、BIOS、sysdata 不入库；Release 测试包带核心，BIOS 需自备

## 仓库结构

```
src\       C# 源码（WinForms + libretro 前端）
tools\     测试/调试工具源码（只提交 .cs，不提交 exe）
handover\  各阶段交接文档
assets\    设置里的机种图标（来源见 assets\icons\SOURCES.txt）
app.manifest / app.ico / build.ps1 / cores.manifest.json
```

## 第三方组件与致谢

- [mGBA](https://mgba.io/)（MPL-2.0）：GBA/GB/GBC 核心
- [melonDS](https://melonds.kuribo64.net/)（GPL-3.0）：NDS 核心
- [Azahar](https://azahar-emu.org/) / Citra（GPL-2.0+）：3DS 核心
- 机种图标来自 Wikimedia Commons，授权与文件页见 `assets\icons\SOURCES.txt`

本仓库不包含任何 Nintendo/SEGA/Sony 的 ROM、BIOS 或系统固件；请使用自己合法持有的文件。
