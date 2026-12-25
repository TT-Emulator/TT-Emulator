# tools — 测试工具与脚本

- `*.cs`：测试工具源码，和项目一起编译。
- `bin\`：已编译的测试工具 `.exe`（原在项目根目录，2026-11-28 整理时移入）。
- `launchers\`：联机启动 `.bat`，已改成从本目录回到项目根启动 `RetroTool.exe`。
- `InstallClassicCores.ps1`、`UpdateTestRomManifest.ps1` 等维护脚本留在 `tools\`。

## 运行方式

从**项目根目录**运行，工作目录保持根目录，例如：

```powershell
.\tools\bin\PspSoakTest.exe "TestRoms\PS\Castlevania-SOTN-CHS.cue" cores\SONY_PLAYSTATION\core\pcsx_rearmed_libretro.dll --secs 20
.\tools\bin\TwoPlayerTest.exe "TestRoms\FC\Contra.nes" fc
.\tools\bin\SettingsTabsTest.exe
```

`tools\bin\` 内有 `cores`、`system`、`saves`、`config`、`assets`、`TestRoms`、`notes`
目录联接（junction），指回项目根目录。原因是这些工具用 `AppDomain.CurrentDomain.BaseDirectory`
找核心/BIOS/存档；不建联接的话，移到 `tools\bin` 后会找不到。

## SS（世嘉土星）测试工具（2026-11-29）

| 工具 | 用途 |
|---|---|
| `bin\SsProbe.exe <core> <rom> [--secs N] [--shot-dir D] [--keys "50:start"]` | 核心级逐秒 fps/长帧/截图，可注入按键 |
| `bin\SsStateTest.exe <rom> [core]` | 真实 MainForm：平台识别、即时存档/读档、倒带快照、32 KB 后备内存 |
| `bin\SsSettingsTest.exe` | SS 设置页（BIOS 状态/区域/卡带/核心）并截图 |
| `bin\Ss2352.exe <iso> <out.cue>` | 2048 数据 ISO → MODE1/2352（验证读盘/启动速度的实验工具） |
| `bin\ScaleBench.exe [宽 高]` | 实测各缩放方案耗时（定位大窗口绘制卡顿：GDI+ 双线性 vs StretchDIBits） |
| `bin\Ps1OptProbe.exe <core> <rom> <none|ntsc-j|ntsc-u|pal>` | PS1 探针：设区域后跑 N 帧存截图，配合 `RETROTOOL_CORE_LOG=1` 看选了哪个 BIOS |
| `bin\Iso2352M2.exe <iso> <out.cue>` | 2048 数据 ISO → 合成 Mode2/2352（诊断 PS1 防拷校验/CD PLAYER 用） |
| `SsAcceptance.ps1` | 一键验收（核心/BIOS/帧率/按键/设置/存档），报告 `_scratch\ss-acceptance-last.txt` |

> PS1 的 2048 数据镜像（.iso / MODE1/2048 cue）载入时会自动展开到 `saves\Cache\PS1\<游戏>\`
> （合成 2352，约 1.18 倍大小，只需一次）；缓存可直接删，下次重新生成。

> 排查“卡不卡”：启动前设 `RETROTOOL_PERF_LOG=1`，程序每秒把 fps/paint/最长帧/音频欠载/倒带快照数
> 写进 `notes\perf.log`（SS 实测日志见 `notes\reports\ss-perf-20261129.log`）。

> 不要单独复制 `tools\bin` 到别的目录，junction 会失效。需要打包时复制整个项目根目录。
### 存储迁移

| 工具 | 用途 |
|---|---|
| `MigrateStorage.ps1` | 旧布局（扁平 cores、system\、saves\Native、MemoryCards）→ 新布局（cores\<机种全称>\core|bios、saves\<机种全称>\…）；先备份到 `notes\backups\storage-<时间戳>\`，可加 `-WhatIf` 预演 |
| `bin\CoreOptionsProbe.exe <core>` | 读出核心 `SET_CORE_OPTIONS` 选项/默认值/可选值（`RETROTOOL_CAPTURE_CORE_OPTIONS=1`），用于功能矩阵/专业设置 |

## Xbox 硬盘镜像（2026-11-30）

| 工具 | 用途 |
|---|---|
| `bin\XboxHddGen.exe <core> <systemDir> <hdd> dashboard` | 让 xemu 核心写出自带官方 Dashboard 镜像（8 GB 虚拟容量，实际约 1.6 MB） |
| `bin\XboxHddGen.exe <core> <systemDir> <hdd> trim` | 走 xemu 的 `xemu_hdd_trim`：清空 X/Y/Z 缓存并重写镜像（985 MB → 5.4 MB，Dashboard/C/E 保留） |
| `bin\XboxHddGen.exe <core> <systemDir> <hdd> blank [sizeGB]` | 写空白 qcow2（未格式化，需自备 Dashboard） |
| `bin\XboxHddTest.exe` | 回归：空白镜像读写头、旧位置→`saves\MICROSOFT_XBOX\hdd\` 迁移、生成、trim |
| `bin\XboxHddUiSmoke.exe` | 回归：新建对话框（规格/容量）+ 进度窗后台线程 |
| `bin\XboxSettingsShot.exe [outDir]` | Xbox 设置页 + 新建对话框截图/越界重叠审计（默认 `screenshots\settings-xbox\`） |

> 这些工具和 `PspSoakTest` / `SettingsTabsTest` 一样**内嵌 src\*.cs**：改过 src 后要重新编译，
> 否则测到的是旧代码。编译示例（在项目根目录）：
> `csc /target:exe /platform:x64 /main:RetroTool.PspSoakTest /out:tools\bin\PspSoakTest.exe tools\PspSoakTest.cs src\*.cs /r:NAudio.dll ...`

## 机种验收补充（2026-11-30）

| 工具 | 用途 |
|---|---|
| `bin\TwoPlayerTest.exe <rom> <sms|gg|ngp>` | 2P 输入验证；SMS 用 `sms`（实测 PASS），GG/NGPC 只有 1P |
| `bin\FirmwareCheckTest.exe` | PS3/PSV/WiiU/X360 系统文件检测回归（pup→pending、装好→ready、WiiU 示例键 vs 用户键） |
| `bin\FirmwareSettingsShot.exe [outDir]` | 四个高级机种设置页截图 + 越界审计（默认 `screenshots\settings-firmware\`） |

> GG/SMS/NGPC 的验收 ROM 是网上可自由获取的 homebrew（BlackCastle、Jazz Jackrabbit GG、SODChess、
> Puzzle Gems、Gears of Fate、Tempest 2K、NGPC 模板），来源/用途写在 `TestRoms\manifest.tsv`。

## 街机（2026-12-13）

| 工具 | 用途 |
|---|---|
| `bin\ArcadeInputTest.exe` | 面板映射回归：3/4/6/8 键槽位、sf2ce 日志、NeoGeo、Targ 的“Coin 1” |
| `bin\ArcadeRouteProbe.exe` | `.zip/.7z` → 街机、核心/BIOS/存档目录 |
| `bin\ArcadeRomIndexTest.exe` | 街机索引：8,997 条、改名 zip/7z 识别、双签名、父 romset 映射（`--sig <包>` 可打印签名） |
| `bin\BuildArcadeIndex.exe <FBNeo DAT> <outDir>` | 从 DAT 生成 `arcade-index.tsv`（8,997 行）+ `arcade-crc.tsv`（8,991 行，区域识别用） |
| `bin\ArcadeStateTest.exe <包>` | 街机即时存档：FBNeo state 大小、serialize/unserialize 字节级 roundtrip、槽位保存/读取（11 项） |
| `arcade-accept.ps1 -Rom <包> [-Keys coin,start,u] [-Wait 4] [-After 2]` | 真实 ROM 验收：启动→投币/开始/按键→前后截图到 `_scratch\arcade-accept\<标签>\` |
| `arcade-table-probe.ps1 [-Names ffight,sf2,mslug,kov,kov3]` | 空壳 romset 探针：不下载版权 ROM，用空 zip 让 FBNeo 打出真实输入表，验证各基板按键→面板映射 |

> 真实 ROM 实测用的是 **MAME 官方免费 ROM 页**（<https://www.mamedev.org/roms/>）的
> `gridlee.zip` / `targ.zip` / `sidetrac.zip` / `teetert.zip` / `circus.zip`，
> 只放在本机 `TestRoms\ARCADE\`，**不随项目/测试包分发**。
