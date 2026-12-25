# TT 模拟器（RetroTool）

**Windows 免安装多机种模拟器：一个 exe、一个文件夹，26 个机种页、29 个机种/形态，从 Game Boy 到 PlayStation Vita。**

> English overview: [README.md](README.md) ｜ 详细操作手册：[MANUAL.zh-CN.md](MANUAL.zh-CN.md)

TT 模拟器（产品名 **TT 模拟器 / TT Emulator**，程序与配置里沿用内部代号 **RetroTool**）是基于 libretro 核心的多机种模拟器前端。它不是"再做一个 RetroArch"：目标是把多机种模拟做成一个**开箱即用、可携带、每个结论都能拿数据复验**的 Windows 日常游玩工具。

![平台](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D4)
![许可](https://img.shields.io/badge/license-GPL--3.0-blue)
![状态](https://img.shields.io/badge/status-pre--1.0-orange)

## 为什么做这个

- **一个 exe、一个目录、不写注册表。** 不需要安装器，不需要额外运行时（用 Windows 10/11 自带的 .NET Framework 4.8）。整个文件夹复制到 U 盘仍然能玩。
- **只暴露这个机种真正需要的选项。** 每个机种一页；上千条核心选项收进"专业核心选项…"，按分类分组、可搜索、带说明。
- **跨机种功能只实现一套。** 即时存档、倒带、变速、内存修改、按键映射、光盘工具、双屏布局在所有机种上用同一套逻辑；核心做不到时菜单置灰并说明原因，而不是悄悄坏掉。
- **结论必须可复验。** README 里每个"能玩"都对应真实主窗口里的游戏、计数器、截图和可重跑的浸泡测试。开发记录与已知边界公开在 [`HANDOFF.md`](HANDOFF.md)。

## 亮点

- **26 个机种页 / 29 个机种与形态**：GB/GBC、GBA、NDS、3DS、FC/NES（含 FDS）、SFC、N64、NGC/Wii、Wii U、SMS/GG、MD、SS、DC、PS1、PS2、PSP、PS3、PSV、Xbox、Xbox 360、MSX、X68000、NeoGeo（AES/MVS + CD）、NGPC、PCE（含 CD-ROM²）。
- **即时存档**：ROM 同目录一个 `.rhs`，31 个槽位（30 个可见 + 1 个隐藏撤销点），带画面缩略图、备注、ROM SHA-256 校验；管理器支持排序、复制、删除、撤销上一次存/读档。
- **倒带**：按住 `Backspace`，最长 60 秒；检查点间隔按核心状态大小自适应（轻量机种 5 次/秒，重机种 1–2 次/秒）；倒带静音，暂停中可前后逐帧。
- **变速 / 逐帧**：10%–200% 常驻速度，`Tab` 快进，`F4` 前进一帧，`Shift+Backspace` 后退一帧。
- **游侠修改**：8/16/32 位数值搜索、变化筛选、锁定、备注、`.yxmod` 配置。
- **光盘工具**：MDX、ISO、CUE+BIN、CCD+IMG、CHD 互转；MDX 全轨解析保留 CD 音轨；`.m3u` 多盘换盘。
- **按盘面识别镜像**：`.iso` 按 PVD/扇区几何/卷标（`PS3VOLUME`、`XGD2DVD_NTSC`、`SEGASATURN`、`PLAYSTATION`、`PSP GAME`…）判断机种，不再靠扩展名，也不再"认不出就当 PSP"。
- **画面**：整数倍 / 等比 / 拉伸缩放，原生 1× 点对点窗口，扫描线（关/轻/中/强），PerMonitorV2 高 DPI（4K/300% 下菜单与文字原生清晰），NDS/3DS 双屏与竖屏。
- **输入**：键盘 + XInput，按机种/玩家分别映射，按真机手柄布局显示（DualShock、NGC、N64、SS、NeoGeo…）；多机种原生 2P，NGC 支持 3P/4P。
- **三种界面语言**：简体中文、繁体中文、English（`设置 → 总设置 → 语言`，重启生效；测试可用 `RETROTOOL_LANG` 强制）。
- **自带验收工具**：调试模式（绿框 + 计时 HUD + 色卡）、逐秒日志，以及 `tools\` 下 140+ 个测试/浸泡/审计工具。

## 截图

| 英文界面 — 总设置 | 按机种的键盘/手柄映射 |
|---|---|
| <img src="docs/images/settings-general.png" width="420" alt="英文界面总设置"> | <img src="docs/images/key-settings.png" width="520" alt="GBA 按键设置"> |

| PS3 —《极品飞车：最高通缉》60.5fps / 0 长帧 | Xbox 360 —《忍者龙剑传 II》60fps / 第 1 章过场 |
|---|---|
| <img src="docs/images/gameplay-ps3.png" width="430" alt="PS3 极品飞车"> | <img src="docs/images/gameplay-x360.png" width="430" alt="Xbox 360 忍者龙剑传 II"> |

| Wii U —《Mutant Mudds》（实验，约 47fps） | PSV —《NFS: Shift》（实验，60fps 菜单） |
|---|---|
| <img src="docs/images/gameplay-wiiu.png" width="430" alt="Wii U Mutant Mudds"> | <img src="docs/images/gameplay-psv.png" width="430" alt="PSV NFS Shift"> |

> 截图来自真实主窗口；为排版裁掉了窗口标题栏和菜单栏。

## 支持的机种

图例：**可玩** = 真实软件已在主窗口启动并推进；**实验** = 能跑，但性能/音频/存档/稳定性仍有明显边界；**规划** = 已定义但尚未接入核心。

### 任天堂掌机

| 机种 | 默认核心（备用） | 状态 | 验收用游戏 |
|---|---|---|---|
| GB / GBC | mGBA | 可玩 | 《Wario Land》《Super Mario Land》《塞尔达 大地/时空之章》 |
| GBA | mGBA（联机分支；官方 nightly 备用） | 可玩 | 《马里奥赛车 Advance》《超级街霸 II Turbo Revival》；联机线实验已暂停 |
| NDS | melonDS | 可玩 | 《恶魔城 苍月》；双屏、触摸、即时存档 |
| 3DS | Azahar | 可玩 | 《马里奥赛车 7》；双屏、竖屏、红蓝 3D |

### 任天堂家用机

| 机种 | 默认核心（备用） | 状态 | 验收用游戏 |
|---|---|---|---|
| FC/NES（含 FDS） | Mesen（FCEUmm） | 可玩 | 《魂斗罗》《坦克大战》；FDS 换面 |
| SFC/SNES | Snes9x | 可玩 | 《恶魔城 XX》 |
| N64 | Mupen64Plus-Next / ParaLLEl N64（Angrylion 软件渲染） | 可玩 | 《恶魔城 默示录外传》；59.8fps、0 长帧 |
| NGC / Wii | Dolphin | 可玩 | 《仙乐传说》《塞尔达 黄昏公主》；Wii 偶发着色器编译停顿 |
| Wii U | Cemu | 实验 | 《Mutant Mudds Super Challenge》；1280×720 画面正确，约 47fps |

### 世嘉

| 机种 | 默认核心（备用） | 状态 | 验收用游戏 |
|---|---|---|---|
| SMS / GG | Genesis Plus GX | 可玩 | 《Black Castle》（SMS）、《Jazz Jackrabbit》（GG） |
| MD / Genesis | Genesis Plus GX | 可玩 | 《街头霸王 2》《炸弹人》；原生 2P |
| SS（世嘉土星） | Beetle Saturn | 可玩 | 《恶魔城 月下夜想曲》日版；59.8fps、0 长帧 |
| DC | Flycast | 可玩 | 《生化危机 代号维罗妮卡》；60/30fps 两段都实测 |

### 索尼

| 机种 | 默认核心（备用） | 状态 | 验收用游戏 |
|---|---|---|---|
| PS1 | Beetle PSX / PCSX-ReARMed / SwanStation | 可玩 | 《月下夜想曲》《寂静岭》；双摇杆、双记忆卡口 |
| PS2 | PCSX2 / ParaLLEl PS2（Play!） | 可玩 | 《恶魔城 无罪者的叹息》；59.8fps、0 长帧 |
| PSP | PPSSPP | 可玩 | 《山脊赛车 2》《战神 斯巴达之魂》；59.9fps |
| PS3 | RPCS3 | 实验 | 《极品飞车：最高通缉》（2012）；60.5fps、0 长帧，少量彩色噪点 |
| PSV | Vita3K | 实验 | 《NFS: Shift》《重力眩晕》；墙面贴图闪烁仍在排查 |

### 其他

| 机种 | 默认核心（备用） | 状态 | 验收用游戏 |
|---|---|---|---|
| Xbox（初代） | xemu | 可玩（有限） | 《Dead or Alive 3》体验版；需 MCPX/Flash BIOS |
| Xbox 360 | Xenia Edge | 实验 | 《忍者龙剑传 II》日版；标题/菜单/第 1 章过场 60fps |
| MSX | fMSX / blueMSX | 可玩 | 《合金装备 2》；60fps |
| X68000 | PX68K | 可玩（仅软盘/硬盘） | 《悪魔城ドラキュラ》；约 52fps |
| NeoGeo（AES/MVS + CD） | FBNeo | 可玩 | 《新说 侍魂 武士道列传》（NeoGeo CD） |
| NGPC | Beetle NeoPop | 可玩 | 《SODChess》；60fps |
| PCE / PCE CD | Beetle PCE | 可玩 | 《Bomberman '93》《PC Genjin》《恶魔城 X 血之轮回》 |

### 规划

| 机种 | 状态 |
|---|---|
| WonderSwan / WS-C | 机种定义与键位已有，尚未接入核心 |

> "可玩"不等于"所有游戏都能跑"：它表示本项目在这台机器上亲自启动并推进过表中游戏，并记录了结果。边界见[已知限制](#已知限制)。

## 快速开始

1. **获取构建**：从 [Releases](https://github.com/TT-Emulator/TT-Emulator/releases) 下载最新包，或按下文从源码构建。目前有两个测试包：约 17 MB 的入门包（GBA/GB/GBC、NDS、3DS）和约 228 MB 的全核心包（66 个核心）；两者都不含 BIOS/固件，需按下面的说明自行放置。Git 仓库不含核心。
2. **解压到可写目录**：文件夹就是"安装"，不写注册表，不依赖 `%APPDATA%`。
3. **放核心与 BIOS**：核心放 `cores\<机种全称>\core\<name>.dll`，BIOS/固件放 `cores\<机种全称>\bios\`；旧的 `cores\<name>.dll` 仍可读。每个机种页会显示准确路径；版本与 SHA-256 见 `cores.manifest.json`。
4. **运行 `RetroTool.exe`**：`Ctrl+O` 打开 ROM、把 ROM 拖进窗口，或命令行直接载入：

   ```powershell
   .\RetroTool.exe "C:\games\game.gba"
   ```

5. **选一次核心**：每个机种页底部有核心下拉，选择写入 `config\settings.txt`；未登记核心会显示但不可选。

### 核心与系统文件

程序不自动下载任何东西。核心从 [libretro buildbot](https://buildbot.libretro.com/nightly/windows/x86_64/latest/) 或上游发布页获取，按 `cores.manifest.json` 校验后放进上面的目录。部分核心需要数据文件：

- **NDS**：可选 `bios7.bin` / `bios9.bin` / `firmware.bin`（没有则用 FreeBIOS）。
- **3DS**：Azahar 的 `sysdata`（共享字体）。
- **PSP**：PPSSPP 的 `assets`，放 `bios\PPSSPP\`。
- **NGC/Wii**：Dolphin 的 `Data\Sys`，放 `bios\dolphin-emu\Sys\`。
- **PS1**：`scph5500.bin` / `scph5501.bin` / `scph5502.bin`。
- **SS**：`sega_101.bin` 或 `mpr-17933.bin`。
- **PS2**：4 MB PS2 BIOS。
- **Xbox**：`mcpx_1.0.bin` + Flash BIOS。
- **PS3 / PSV**：官方固件包。
- **Wii U**：`keys.txt` 与系统标题。
- **Xbox 360**：不需要固件。

ROM、BIOS、固件、密钥和核心都**不**在本仓库内。

## 默认按键

下面是 GBA 的默认值；每个机种、每位玩家都能在 `设置 → 按键设置…` 里单独改。

| 动作 | 键盘 | 动作 | 键盘 |
|---|---|---|---|
| 十字键 | 方向键 | A / B | `X` / `Z` |
| L / R | `A` / `S` | Start / Select | `Enter` / `右 Shift` |
| 存档到槽位 1–12 | `Ctrl+F1`–`F12` | 从槽位 1–12 读档 | `Shift+F1`–`F12` |
| 快进（按住） | `Tab` | 暂停 / 继续 | `Esc` |
| 逐帧前进 | `F4` | 后退一帧 | `Shift+Backspace` |
| 倒带（按住） | `Backspace` | 全屏 | `F11` |
| 系统设置 | `F1` | 切换缩放模式 | `F2` |
| 游侠修改 | `F3` | 音量 ±10% | `Ctrl+↑` / `Ctrl+↓` |
| 换盘 / FDS 换面 | `F9` | 调试模式 | `Ctrl+Shift+D` / `RETROTOOL_DEBUG=1` |

> `F4` 是逐帧；调试模式是验收工具（工具菜单或 `Ctrl+Shift+D`），会在画面上叠绿框、计时 HUD 和色卡，不适合日常游玩。

## 存档、即时存档与可携带性

```
<游戏>.gba                你的 ROM（不改动）
<游戏>.rhs                所有即时存档：31 槽 + 缩略图 + 备注 + ROM SHA-256
saves\
  NINTENDO_GAME_BOY_ADVANCE\<ROM 名>\save1.sav
  SONY_PLAYSTATION\memorycard1.mcd        （128 KB 记忆卡，支持两个卡口）
  SEGA_SATURN\memorycard1.sav             （32 KB 后备内存）
  SONY_PLAYSTATION_PORTABLE\memorystick1\ （整张 PSP 记忆棒）
  NINTENDO_3DS\user\Azahar\               （整个 3DS user 目录）
config\
  settings.txt              全局与各机种设置
  keys-<机种>.txt           各机种/各玩家的键盘与手柄映射
  core-options\<机种>.txt
```

- 即时存档跟 ROM 走，移动游戏目录就带走了存档；ROM 目录必须可写。
- 电池存档、记忆卡、整机存储放在 `saves\<机种>\`，换电脑、重装、复制目录都不会丢。
- 旧版 `saves\State\<机种>\<游戏>\slot_XX.rhs` 会在首次载入时自动导入。
- `.rhs` 会校验 ROM SHA-256，ROM 不匹配时拒绝读取，避免把存档读进另一份游戏。

## 光盘与镜像工具

`文件 → ROM 操作`：

- **光盘镜像转换**：MDX（Daemon Tools）、ISO、CUE+BIN、CCD+IMG、裸 2352 `.img`、CHD → ISO / CUE+BIN / CHD。
- **MDX 全轨解析**：读 64 字节头里的 `footer_offset`，按数据区长度 + ISO PVD 反推数据轨/音轨分界；转 CUE/BIN 会保留 CD 音轨（2352/扇区 + 2 秒 pregap），转 ISO 只留数据轨并提示。
- **PS1 2048 镜像**：首次载入展开成 2352 Mode2 缓存（`saves\Cache\PS1\`），否则 BIOS 会进 CD PLAYER；这类镜像自动用 PCSX-ReARMed。
- **3DS CIA → CCI**、**Xbox >4 GB ISO 深层扫描**、**`.m3u` 多盘**（`F9` 换盘）。
- **按盘面识别**：容器 magic + 扇区几何 + PVD sysid/volid + `SYSTEM.CNF` + 根目录。回归 **23/23 张真实样盘**（PS1/PS2/PS3/PSP/SS/DC/PCE-CD/NGC/Xbox/X360/X68K/WiiU/GDI/m3u/CUE/CSO）。
- **CHD** 依赖外部 `chdman.exe`；CDI 与 NeoGeo CD 仍缺真实样盘，边界已写进文档。

## 从源码构建

要求：Windows 10/11 x64、.NET Framework 4.8，以及 Visual Studio Build Tools 的 Roslyn C# 编译器。脚本保留了系统自带 `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 的回退，但当前源码需要 Roslyn 级别的 C# 支持。

> 仓库只跟踪源码，不跟踪二进制。首次构建前，请把发布包里（或从 NuGet 取）的运行时依赖放到仓库根目录：`NAudio.dll`、`Concentus.dll`、`SDL2.dll`、`System.Buffers.dll`、`System.Memory.dll`、`System.Numerics.Vectors.dll`、`System.Runtime.CompilerServices.Unsafe.dll`。

```powershell
git clone https://github.com/TT-Emulator/TT-Emulator.git
cd TT-Emulator
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\build-tools.ps1
.\RetroTool.exe
```

`build.ps1` 把 `src\*.cs` 编译成 `RetroTool.exe`，带 `/codepage:65001`（UTF-8 源码）、PerMonitorV2 manifest 和程序图标。`tools\build-tools.ps1` 重建 `tools\bin\` 下的测试/诊断工具；改了 `src\` 之后务必重跑，否则测试可能在测旧二进制。

> 程序运行中不要覆盖 `RetroTool.exe`（会 `CS0016`）。请正常关窗，让 SRAM 落盘。

### 自改核心源码

我们对 mGBA、melonDS DS、Azahar、FBNeo、Cemu、Vita3K 的改造以源码快照/补丁形式归档在 [`custom-cores/`](custom-cores/README.md)，并包含配套的 NDS WiFi 服务；各核心保留上游许可证。编译后的核心 DLL 随发布包提供，不存进 Git 分支。

## 怎么复验

原则很简单：不接受"应该没问题"。功能算完成，必须真实游戏在真实主窗口跑起来，数字对得上。

```powershell
# 结构回归
.\tools\bin\SettingsTabsTest.exe          # 150/150：27 个选项卡、无重叠、构造 <1.5 秒
.\tools\bin\ControllerLayoutTest.exe      # 105/105：真机按键布局
.\tools\bin\KeySettingsTest.exe           # 30/30：键盘/手柄重映射
.\tools\bin\LanguageTest.exe              # 17/17：简中/繁中/英文
.\tools\bin\DiscIdentifyTest.exe .\TestRoms .\notes\reports\disc-identify-report.txt  # 23/23

# 资产审计：主/备用核心、BIOS、外部绝对链接
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\AuditAssets.ps1

# 真实主窗口逐秒 fps / 长帧 / 音频 / 截图
.\tools\bin\PspSoakTest.exe "<rom 或 cue>" --secs 60 --shot-dir .\screenshots\verify --shot-every 10
```

- **调试模式**（`RETROTOOL_DEBUG=1` 启动，或游戏中 `Ctrl+Shift+D`）会画绿框、计时 HUD、色卡，并写 `notes\debug-state.log`、`notes\audio-scope.log` 和可直接判读的截图。
- **性能日志**：`RETROTOOL_PERF_LOG=1` 每秒写 `notes\perf.log`（fps、绘制耗时、最长帧、长帧数、音频欠载）；`RETROTOOL_CORE_LOG=1` 抓核心自己的日志。
- **证据在仓库里**：截图在 `screenshots\`，报告在 `notes\reports\`，每轮的根因/修法/回滚点写在 [`HANDOFF.md`](HANDOFF.md)。

## 已知限制

- **仅 Windows**（10/11 x64）；没有 Linux/macOS/Android/ARM 版。
- **没有 TAS 工具链**：不做输入录制/回放、逐帧输入表、BizHawk 导出。变速、逐帧、倒带是有的。
- **没有游戏库/刮削/封面墙**：它是播放器，不是媒体中心。
- **没有通用着色器链**：只有扫描线和机种主题，不能挂 RetroArch 的 shader。
- **N64 只有 Angrylion 软件渲染**：精确，但只有原生分辨率输出，没有高清放大。
- **重机种边界**：PS2 倒带关闭（每份状态约 46 MB）、2P 未实测；DC 的 VMU 仍不被游戏识别；Xbox 只验过一款体验版；X68000 不支持 CD（只支持软盘/硬盘镜像）。
- **Wii U / PS3 / Xbox 360 / PSV 仍是实验状态**：Wii U 约 47fps（720p 同步回读是瓶颈）；PS3 软件呈现路径有少量彩色噪点；X360 只推进到第 1 章过场，未到战斗，音频未单独取证；PSV 有墙面贴图闪烁待查，即时存档已暂停开发。
- **即时存档需要 ROM 目录可写**：只读介质能玩，但不能存即时存档。
- **GBA 联机线和 NDS 本地无线仍是实验，且当前暂停**：只支持两人、TCP/局域网，没有加密和鉴权，不是互联网对战，也不计入"可玩"承诺。
- **不自动下载核心/BIOS**：核心与 BIOS 由用户自备；不附带商业 ROM/BIOS/固件/密钥。
- **核心体积大**：本机测试集是 66 个 libretro DLL（约 755 MB），这是"离线可玩、不下载核心"的代价。
- **高 DPI**：已支持 PerMonitorV2；改完 Windows 缩放比例后，个别布局可能要重启程序才完全正确。
- **没有代码签名**：Windows SmartScreen 可能提示；发布页会公布可用的 SHA-256，也可以自己本地编译。

## 路线图

按收益/风险排序，不代表承诺日期：

1. 剩余重机种（N64/PS2/NGC/Wii）的后台序列化倒带。
2. Dreamcast VMU：让游戏真正识别记忆卡。
3. X68000 CD：SCSI IOCS + 虚拟 CD，或内置 CD 控制器。
4. 补真实游戏验收：PS2 存档/2P、Xbox 更多游戏、NGC 4 人对战。
5. 稳定 Wii U / PS3 / X360 / PSV（PBO 异步回读、音频取证、长跑）。
6. 画面：VRR/高刷排帧、全屏长测、主题换肤。
7. ROM 魔改工作台：点画面取图块/精灵/文本 → 预览替换 → 临时 ROM + 回滚 → 导出。

## 文档

深度文档目前以中文为主；英文入口是 [README.md](README.md)。

| 文档 | 内容 |
|---|---|
| [`MANUAL.zh-CN.md`](MANUAL.zh-CN.md) | 详细中文操作手册（存档、倒带、音频、联机、游侠修改等） |
| [`项目介绍.md`](项目介绍.md) | 中文项目介绍、与 RetroArch/BizHawk 的取舍对比、设计原则 |
| [`HANDOFF.md`](HANDOFF.md) | 开发日志：每一轮的根因、证据、回滚路径与已知问题 |
| [`handover/0-项目总目标.md`](handover/0-项目总目标.md) | 项目目标与验收哲学 |
| [`handover/`](handover/) | 逐机种交接文档（带实测数字） |
| [`cores.manifest.json`](cores.manifest.json) | 核心版本、许可与 SHA-256 |
| [`screenshots/`](screenshots/) | 验收截图与调试模式截图 |

## 反馈

- **Bug / 打不开 / 黑屏 / 卡顿 / 声音异常 / 按键不生效** → 开 [Issue](https://github.com/TT-Emulator/TT-Emulator/issues/new/choose)（有表单，按项填）。
- **配置、手感、兼容性心得、截图** → [Discussions](https://github.com/TT-Emulator/TT-Emulator/discussions)。

有效反馈请带 5 项（缺一项大概率无法复现）：

1. **版本**：帮助 → 关于里的版本行和核心名，或 exe 大小/修改时间；
2. **机种 + 核心**：例如 `NDS + melonDS DS 1.4.0-ttver1-20261128`；
3. **游戏名/编号**：**不要附 ROM、BIOS、存档、3DS sysdata**（版权原因收不了）；
4. **现象 + 复现步骤**：第几秒、点了哪个菜单、单/双窗口、是否联机模式；
5. **数据**：`platform=...`、`av=宽x高`、`fps=`、`clicks=` 这类日志行（诊断开关见 `HANDOFF.md`）。

[已知限制](#已知限制)里写明的边界不用重复报；也不要用"听起来有爆音"代替数据，贴 `clicks/dropped` 快得多。

## 许可与致谢

- 本仓库的**前端源码**以 **GNU General Public License v3.0** 发布，见 [`LICENSE`](LICENSE)。
- **libretro 核心**是第三方软件，各自保留原许可（MPL-2.0、GPL-2.0/3.0 等）；版本、上游来源与哈希见 [`cores.manifest.json`](cores.manifest.json)。随程序分发 GPL 核心时仍按 GPL 处理。
- 不附带任何 **ROM、BIOS、固件、密钥或版权系统文件**；用户需自行合法提供。
- 感谢 libretro 项目，以及 mGBA、melonDS、Azahar、PPSSPP、Mesen、Snes9x、Genesis Plus GX、Beetle PSX/Saturn/PCE、Mupen64Plus/ParaLLEl N64、Dolphin、Cemu、RPCS3、Xenia、xemu、Flycast、FBNeo、fMSX、PX68K、Vita3K 等核心的作者。
- TT 模拟器与任天堂、世嘉、索尼、微软、NEC、SNK、夏普均无隶属关系；所有商标归其所有者。
