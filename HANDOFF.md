# RetroTool 交接文档（索引）

> **当前计划（2026-12-06 20:35，按优先级）**
> 1. **用户自选“需要解包/安装的机种数据”位置（第一优先）**：PSV 第一版已完成——
>    `工具 → PSV 游戏数据目录…`，默认 `我的文档\TT-Emulator\PSV`；`ux0` 用目录联接指向
>    用户目录，`cache` 同根，固件 `os0/vs0` 留在程序目录；设置键 `psvdata=`。
>    下一步按 **PS3 `dev_hdd0` → WiiU MLC → 3DS 用户数据 → PSP/PS2/DC 可选** 推广，
>    统一做成“数据目录表 + junction”，详见 [3.32](handover/3.32-可自选解包数据目录.md)。
> 2. **公开 r2 包重打**：GitHub r2 资产仍是旧 exe；用当前 `0B856E…` 重打全核心/入门包，
>    同步 SHA256、README 与 Release。
> 3. **重机种性能/验收**：Wii U PBO 回读、PS3 彩色噪点、X360 到第一场战斗、PSV 贴图闪烁。
> 4. **朋友包/文档一致性**：桌面 `TT模拟器` r2c 与公开包、README、HANDOFF 的版本号/哈希保持一致。

> **⚠️ PSV 即时存档：2026-12-04 起暂停开发，入口已关闭。** 用户决定停止继续投入；
> 工具菜单里的「PSV 即时存档（实验）」与「PSV 倒带可行性标定」已删除，
> 旧 `settings.txt` 的 `psvstateexperiment=On` / `rewindcalib=On` 被忽略并写回 Off，
> `SaveState` / `LoadState` 对 PSV 直接拒绝；核心 Release 的 `PAGE_NAME_TRACKING` 已回退 false。
> 暂停前的计划、代码位置与全部证据仍在 `handover\3.27-PSV即时存档-宿主状态重构计划.md`
> 与 `handover\3.26-PSV即时存档可行性.md`（恢复时按原顺序继续）。
> **同轮（2026-12-04）**：**Xbox 360 商业游戏首次跑通**——《忍者龙剑传 II》日版 ISO
> （7,835,492,352 B，XGD2）在 Xenia Edge + 前端 Vulkan 下出标题/菜单/第 1 章过场，
> **60.0–61.2fps / 0 长帧**（`screenshots\x360-ninja{,2,3}\`）；此前 `.iso` 会落到 PSP，
> 本轮新增 `Platform.LooksLikeXbox360Iso()`（`XGDnDVD` + XGD2/3 固定大小）。
> 未到第一场战斗（开场过场 >2 分钟）、音频未单独验收。详见 3.12 §3.3。
>
> **同轮（2026-12-04）**：修《重力眩晕》运行时"部分墙面贴图黑一瞬间"——移除暂停前遗留的
> 两个常驻实验扰动（倒带标定每 ~4 s 扫 518 MB guest 页 + 页名跟踪），新增
> `TextureFlickerProbe` 与核心 `RETROTOOL_TEX_TRACE`；2× 城内行走 65 s 探针 0 次局部黑闪
> （对照轮只报真实黑鸟/镜头转场）。证据与命令见
> `handover\3.28-PSV即时存档暂停与贴图闪烁排查.md`。
> 入口回归 `tools\bin\PsvPauseTest.exe`：`menu entries state=False calib=False`、两个字段 false、`RESULT: PASS`。
> 边界如实记在 3.28 §4：65 s 目标场景本机没复现，旧版也没留下闪烁瞬间证据，**根因未精确到单行**；
> 本轮按"移除常驻扰动 + 重编核心"收口，没有改 Vita3K 深度/阴影算法、没有降 1×。
> 当前构建（2026-12-04 08:07）：`RetroTool.exe` **976,384 B**，SHA-256
> `3CBB627BA9C022C15B0FDA2B26253A5244E55D799C7E07F823BBB9C37CCD8758`；
> PSV 核心 **33,425,408 B @ 07:29:18**，SHA-256
> `88E9EA009C7CBFBB800D685EC8B6A458A60924D26EBE3908555F778350BD6E7F`。

> **2026-12-06 本轮（交接档 + 三件事）** ——
> ① **根目录按总则整理**：隐藏 GUID `*_RetroTool.exe` 2 个、`RetroTool.exe.bak-*` 3 个归档到
> `历史版本\v0.8-<时间>-<标签>\`（每个有 `版本信息.txt`）；根目录日志/报告 → `notes\reports\`、
> 根截图 → `screenshots\legacy\`、raw 帧转储 → `notes\reports\raw-20261206\`；清单
> `notes\organize-root-20261206.tsv`（28 项）。根目录现在只剩 1 个 `RetroTool.exe`、构建/文档/运行时 DLL/资产目录。
> ② **真机手柄布局逐机种核对并改键位**：见 [3.29](handover/3.29-手柄布局与键位真机对照.md)。
> 修掉 **PSV 多 L2/R2/L3/R3 且 L/R=None、NGP 多 Select、SMS/GG 多 Select、Saturn 多 Select/Mode、
> MSX/X68000 多 Start/Select、NES A/B 错位、NeoGeo C/D 写反、N64 主摇杆缺失、X360 标签 White/Black、
> WiiU 多 Select** 等；`ControllerLayoutTest` **105/105 PASS**，`KeySettingsTest` 30/30，
> 设置页回归 `SettingsTabsTest` 150/150。旧配置迁移备份 `notes\backups\keys-before-20261206\`（93 文件），
> 差异 `notes\reports\key-layout-migrate-report*.txt`。`TwoPlayerTest` FC/SMS 实测 PASS
> （FC 2P 确认无 Start/Select；SMS 2P 1/2+PAUSE 到 port1）。
> ③ **光盘镜像统一识别**：新增 `src\DiscImage.cs` / `src\DiscReaders.cs` / `src\DiscIdentifier.cs`，
> 按容器 magic + 扇区几何 + PVD sysid/volid + SYSTEM.CNF + 根目录判断；`DiscIdentifyTest`
> 用 TestRoms 真实样盘 **23/23 PASS**（PS/PS2/PS3/PSP/SS/DC/PCE-CD/GC/Xbox/X360/X68K/WiiU/GDI/m3u/CUE）；
> PS1/PCE-CD 还用真实核心载入复核（59.9 / 59.7fps、0 长帧），CSO（未压缩+deflate）也实测能读到 PVD。
> 删除 `.iso/.chd/.cso → PSP` 兜底；认不出时弹窗列出证据并返回 `None`。
> 文档 [3.30-光盘镜像识别.md](handover/3.30-光盘镜像识别.md)；CHD（LZMA/CD 专用压缩）、CDI、
> NeoGeo CD 的真实样盘回归仍缺，边界已写清。
> 当前构建（2026-12-06 11:55）：`RetroTool.exe` **1,009,152 B**，SHA-256
> `C2EF1E9C29D2987D5F4B45EFEEBB04D7D16FA4F0CB5531DEA837329F490BC584`。

> **2026-12-06 第二轮（界面 / 按键设置 / 多语言）** ——
> ① **界面简化**：系统设置各机种页的 `PlatformDef.Note`、GC 安装 Sys、WiiU/PS3/X360/PSV 固件指南
> 全部收进右上角 **`?`** 按钮；页头只留“【机种】+ 核心：xxx”；总设置保留选项 + 原有 `?`。
> ② **按键设置重做**：见 [3.31-界面与语言.md](handover/3.31-界面与语言.md)。每机种一页，页内 1P/2P
> （NGC 额外 3P/4P），中间是程序绘制的手柄线稿，动作按钮用引线指向手柄按键；点按钮后按键盘/手柄
> 分别写键盘键/手柄映射，两套共存；下方左右摇杆框含方向键、交换左右摇杆、L3/R3。
> 旧版两个大 ListBox 和长提示已删除；隐藏 `keyList/padList` 仅用于旧探针兼容。
> ③ **多语言**：`系统设置 → 总设置 → 语言`（简体中文 / 繁体中文 / English），保存
> `language=zh-CN|zh-TW|en`，重启生效；`src\Localization.cs` 统一 `T()`/`Apply()`，繁中字符+词组转换，
> 英文精确词条，未命中回退简中；`RETROTOOL_LANG` 可强制语言（截图/测试用）。
> 回归：`ControllerLayoutTest 105/105`、`KeySettingsTest 30/30`、`LanguageTest 17/17`、
> `SettingsTabsTest 150/150`；截图 `screenshots\key-settings\keys-*.png`、`screenshots\settings-dpi\{general,ps}.png`。
> 当前构建（2026-12-06 13:36）：`RetroTool.exe` **1,074,176 B**，SHA-256
> `A7D2F5217E3783B58B8D8AF49122998FC1A6D3F53E660B79888EE8BAE3F5A7CB`。

> **2026-12-06 第三轮（README / GitHub 同步约定）** ——
> 公共仓库 `C:\Users\wxj85\Desktop\TT-Emulator-Repo`（GitHub `TT-Emulator`）的 **`README.md` 是英文版，
> 只存在于 Git**；本地 `RetroTool\README.md` 保持原来的中文手册，**同步源码时不要用本地 README
> 覆盖仓库 README**。中文概览 `README.zh-CN.md`、详细手册 `MANUAL.zh-CN.md` 与 `docs\images\` 也只在仓库维护。
> 本轮把 `src\`、`tools\`（.cs/.ps1）、`handover\`、`build.ps1`、`HANDOFF.md` 和 10 个缺失的机种图标同步到仓库；
> `build.ps1` 与 `tools\build-tools.ps1` 均构建通过，`SettingsTabsTest 150/150`、`KeySettingsTest 30/30`、
> `ControllerLayoutTest 105/105`、`LanguageTest 17/17`、`DiscIdentifyTest 23/23`。
>
> **测试包已更新**：`v0.1-test-20261206` 同时提供两个包——
> ① 入门包 `TT-Emulator-test-20261206.zip`，**17,121,523 B**，SHA-256
> `0314F0387B0D525A360530CDD43B737ADEB81247EFD38FA80B50CDFA6FA5D0C4`，含 GBA/GB/GBC（mGBA）、
> NDS（melonDS）、3DS（Azahar）三个核心；
> ② 全核心包 r2 `TT-Emulator-test-20261206-full-r2.zip`，**239,351,707 B**，SHA-256
> `314E532B997CD874073C11AEB1BE356E321D42673ED1B3DC9551046C3F0C9684`，含全部 66 个 core DLL
> 和 Dolphin Sys / PPSSPP assets。r2 补了 `tools\bin\7za.exe`（PSV 压缩包）、VC++ 2015-2022
> 运行库（X360/PSV/重核心）、`vulkan-1.dll`（RPCS3 载入）和 Xenia 的 Ninja Gaiden II patch；
> 旧的 `-full.zip` 已删除（朋友实测 PS3/X360/PSV 打不开，原因是缺这些运行组件和 patch）。
> PS3/PSV 仍必须自备固件：PS3 要 `cores\SONY_PLAYSTATION_3\bios\rpcs3\dev_flash`（或 PS3UPDAT.PUP），
> PSV 要 `cores\SONY_PLAYSTATION_VITA\bios\vita3k\PSVUPDAT.PUP`；只带核心不能跑。
> 两个包的 `RetroTool.exe` 相同：**1,074,176 B**，SHA-256
> `C4CE4EC22CA05E8FF5ABB658F18D6F9FC40E3DB71DA3D72C8E3F72D175315AF8`。发布页：
> https://github.com/TT-Emulator/TT-Emulator/releases/tag/v0.1-test-20261206

> **2026-12-06 第四轮（PS3 vfs / PSV 数据目录 / 桌面朋友包 r2c）** ——
> ① **PS3《极品飞车》仍报“核心无法载入这个 ROM”**：根因不是固件/核心，而是
> `cores\SONY_PLAYSTATION_3\bios\rpcs3\config\vfs.yml` 的 `$(EmulatorDir)` 是**相对路径**
> `./cores/SONY_PLAYSTATION_3/bios/rpcs3/`。RPCS3 按进程工作目录解析，双击启动时工作目录
> 不一定是程序目录，于是找不到 `dev_flash`，日志出现 `Firmware not installed` +
> `sys_game: Error parsing firmware version`，`retro_load_game=false`。
> 修法：`src\MainForm.cs` 新增 `EnsurePs3Vfs()`，每次 PS3 载入前把 `$(EmulatorDir)` 写成
> `Path.GetFullPath(cores\...\bios\rpcs3)` 的绝对路径；`--smoke` 实测 exit 0、`platform=PS3`、
> `av=1280x720`，日志不再有固件错误。
> ② **PSV 解包数据不写进 cores**：新增 `src\PsvData.cs`，`src\PsvArchive.cs` 增加 `CacheRoot`，
> `MainForm` 增加 `psvdata=`、`工具 → PSV 游戏数据目录…`；默认
> `我的文档\TT-Emulator\PSV`，`ux0` 用目录联接指向 `<root>\ux0`，缓存到 `<root>\cache`，
> 固件 `os0/vs0` 留在程序目录。VitaPong 实测 `platform=PSV`、junction 生效、9 个文件写进
> 外部 `ux0\app`；`psvdata=...\PSV-Alt` 也验证能切换。详见 [3.32](handover/3.32-可自选解包数据目录.md)。
> ③ **桌面 `C:\Users\wxj85\Desktop\TT模拟器` 更新为 r2c 朋友包**：新 exe **1,078,784 B**，
> SHA-256 `0B856E20CF19353FD4534BC655A8B1ACDD1E6DD3AC61DC73463A976349A92791`；
> 清掉 PSV 解包数据、`psv-cache`、PS3 cache、`saves`/`notes`、`recent`/`lastRomDir`；
> 当前无 `ux0` 联接（首次载入 PSV 时创建）；PS3 `dev_flash` 1,075 文件、PSV `os0` 69 文件；
> 备份 `C:\Users\wxj85\Desktop\RetroTool-backups\TT模拟器-before-r2-20261206-1945`。
> ④ **GitHub 源码** `master` 已含 PS3 vfs 与 PSV 数据目录（`fb39afa`）；**公开 r2 资产仍是旧 exe**，
> 重打公开包时一并更新；桌面 r2c 与公开包不要混用。

> **项目状态：2026-11-30 当前版本（27 个机种选项卡；N64/GC/Wii/PS2/MSX/NEOGEO/DC 等已跑真实游戏）**
> 当前 `RetroTool.exe`：**822,272 B**，SHA-256 `155BC58E7158C536B7AF9442DC4756F04E2D07255DF9D52E15F8072054335305`；
> 构建时间 2026-11-30 21:27:54（WiiU 音频守卫修复后重建）；本工作目录是 git 仓库（有未提交改动；仓库副本见下方 GitHub 约定），工作区无未归档 exe。
>
> **这次（第九十轮，2026-11-30）：GG/SMS/NGPC 真实游戏验收 + 四个大机种的系统文件检测** ——
> 从网上下载**免费 homebrew** 收进 `TestRoms\`（Black Castle SMS/GG、Jazz Jackrabbit GG、Tempest 2K、
> SODChess / Puzzle Gems / Gears of Fate / Another Day in Hell / NGPC 模板；来源见 `TestRoms\manifest.tsv`），
> 真实主窗口验收：**SMS 59.9fps、GG 59.8fps、NGPC SODChess 60.0fps，全部 0 长帧 PASS**；
> SMS 2P PASS；三者都**不需要 BIOS**（NGPC 走内置 HLE）。
> 顺手修掉一个真 bug：`GetGameKeys()` 的老 `keys.txt` 回退名单漏了新机种，SMS 拿到 GBA 的 `start=G`，
> 按 Enter 不能开始 → 现在只有 GB/GBC/GBA 沿用老配置，其它机种用各自默认键。
> Wii U/PS3/X360/PSV：新增 `src\FirmwareCheck.cs`，设置页显示 **PS3UPDAT.PUP / PSVUPDAT.PUP / Cemu\keys.txt**
> 状态 + “打开系统文件夹/重新检查”，缺固件时标题栏常驻 `· 缺PSV固件`，载入失败对话框写明缺件；
> X360 确认不需要固件。**版权固件仍等用户提供**（PS3/PSV 固件、Wii U keys、四机种游戏）。
> 回归：`SettingsTabsTest 149/149`、`XboxHddTest`、`XboxHddUiSmoke`、`FirmwareCheckTest`、`TwoPlayerTest sms`、
> `AuditAssets` 全 PASS；新增 `tools\build-tools.ps1`（改过 src 后一键重编内嵌工具，踩过旧工具误测的坑）。
> 证据截图 `screenshots\sms-soak\`、`gg-soak\`、`ngpc-soak\`、`settings-firmware\`、`psv-firmware-hint\`。
>
> **同轮补 2（2026-11-30 晚）：官方固件 + PSV 真实游戏，PS3 画面问题待修** ——
> 用户授权“官网放出的可以下载、ROM 只作开发测试”后：从索尼官方下载 **PS3 4.92 `PS3UPDAT.PUP`（206,177,436 B）**
> 和 **PSV 3.74 `PSVUPDAT.PUP`（133,834,240 B；别用 56,768,512 B 的 PSP2UPDAT 包源）**，
> 分别安装出 `bios\rpcs3\dev_flash`（1,075 文件）和 `bios\vita3k\os0`（69 文件）。
>
> **同轮补 3（2026-11-30 深夜）：Wii U 解密内容跑通、BIOS 补齐** ——
> **Wii U：✅ 画面跑通**——`Mutant Mudds Super Challenge` Event Preview（Nindies@Home 的**解密 Loadiine 内容**，
> `code\_uberMudds.rpx` + content/meta）在 Cemu 下 1280×720 画面完全正确（`screenshots\wiiu-game\t020.png`），
> **不需要 keys**；去掉每帧 `glFinish` 后从 16.8fps 提到 **47.5fps**（仍低于 60，瓶颈是 720p 同步回读，下一步 PBO）。
> 加密 `.wud/.wua` 仍需有效 keys。**PS3 画面问题（以 NFSSE 完整数据为准）**：NFSSE 的 **2.97 MB PKG 只是端口 EBOOT**
> （3,051,824 B），真正数据是从 NFS SE 光盘镜像取的 **1,235 文件 / 497.7 MB**（`NFS_WIN.EXE` 1,069,056 B + FRONTEND/SIMDATA/GAMEDATA）；
> 游戏能启动、**62.1fps / 0 长帧**，但画面仍是彩色噪声。**TLOU 的 131 MB 只是启动器**（EBOOT 20 MB，`NPHA80246`），
> 完整 Demo 约 2 GB、没下载，**不作为验收**。已定位 **根因**：RPCS3 libretro 默认请求 `RETRO_HW_CONTEXT_VULKAN=6`，
> 本前端只有 OpenGL，核心把 Vulkan 渲染目标指针（`0x7FFD…`）当 `video_cb` 的 data 传来 → `glReadPixels` 只能读到垃圾；
> 强制 `rpcs3_renderer=opengl`（值是小写）后改请求 GL 4.6，画面仍是噪声/黑屏，已回退。
> **结论：GL-only 前端修不好 PS3，需要 Vulkan 回读或 RPCS3 独立版。**
> 之后又读了 RPCS3 libretro 源码（`git.libretro.com/libretro/rpcs3-libretro`，分支 `libretro`）：
> `setup_hw_render()` 默认 `RETRO_HW_CONTEXT_VULKAN=6`；`rpcs3_renderer=opengl` 时会按 4.6→3.3 请求 `OPENGL_CORE`，
> 并把共享纹理 blit 到 `get_current_framebuffer()` 返回的前端 FBO。按这个契约实测（强制 opengl + 整张 FBO 回读 + glFinish）
> 仍只有噪声/黑屏，说明它的 RSX 线程/共享纹理握手与我们的单上下文 GlHost 不兼容，实验已全部回退。
>
> **PS3 真实商业游戏（用户提供）**：`TestRoms\PS3\Need for Speed - Most Wanted - A Criterion Game (Japan).iso`（**4,725.6 MB**）
> —— PS3VOLUME 嗅探正常，RPCS3 启动 **60.3fps / 0 长帧**；`video_cb` 的 data 是 **VkImage 指针**（约 5.3e9），画面全黑，
> 再次印证 Vulkan 根因（不是内容/大小问题）。
>
> **同轮补 5（2026-11-30 晚）：PS3 画面攻克 ✅** —— 读 RPCS3 libretro 源码找到官方 fallback：前端**拒绝 Vulkan 的 SET_HW_RENDER** 时，
> 核心走 `Vulkan without a hardware context - frames are copied back through memory`，把 XRGB8888 像素经 `video_cb` 交给前端。
> 前端加 `RejectVulkan`（只对 PS3 生效，`LibretroCore.cs` + `MainForm.cs`）后实测：NFS MW 日版 ISO **100 秒 avg_fps 60.5 / avg_paint 60.1 / 0 长帧**，
> 标题（Criterion/MOST WANTED）、边距设置、桥/城市/水面 3D 全部出画面（`screenshots\ps3-game\`）；按键可推进流程。
> PSV/PS2/WiiU 回归均 PASS。遗留：画面有少量粉/绿噪点；NFSSE 的 PKG 载入后仍黑屏（安装→启动流程待查）。
>
> **同轮补 6：设置页打开慢（第三次）已根治** —— `RETROTOOL_SETTINGS_TRACE=1` 分阶段计时抓到
> `BuildPlatformTabs` 占 **2.69 s**：每个机种页 `FillCoreBox → CoreRegistry.ScanCores` 都做一次
> `Directory.GetFiles(cores, "*.dll", AllDirectories)`；cores\ 现在含 PS3 的 `dev_flash`/`dev_hdd0`（上千文件），
> 27 个页累计约 2.7 s。修法：`CoreRegistry.GetCoreDllFiles()` 缓存 DLL 列表，只扫规范布局
> （`cores\*.dll`、`cores\<机种>\core\*.dll`、`cores\<机种>\*.dll`），目录时间戳变化 / “刷新核心 BIOS” / `RescanAll()` 时失效。
> **实测：设置页构造 2.79 s → 0.26 s；`FirmwareSettingsShot` 进程总耗时 3.85 s → 1.29 s；`SettingsTabsTest` 99.6 s → 1.2 s。**
> 并在 `SettingsTabsTest` 加防回归断言：首次构造必须 **<1.5 s**（实测 263 ms），否则直接红。
>
> **同轮补 7：300% DPI 下“原生 720p 窗口”跑通（PerMonitorV2）** —— 之前 `RETROTOOL_WIN=1280x720`
> 设进去窗口只有 447×278，原因是进程为 system-DPI-aware + WinForms 自动缩放把尺寸当逻辑像素又缩 1/3。
> 改 `app.manifest` 为 **PerMonitorV2, PerMonitor**；窗口尺寸改用 `AdjustWindowRectEx + SetWindowPos`
> 按**设备像素**落（`SetClientContentDevice`）；“整数倍”模式（F2 切到 Integer / 启动即 Integer）会自动吸附到
> 帧尺寸整数倍，设置菜单新增 **“原生 1× 窗口（点对点）”**；`LibretroCore.FrameSize` 提供核心原始分辨率。
> 实测（NFS MW，4K@300%）：**1280×720 内容区窗口 = 1340×889 外框**（`screenshots\_scratch\ps3-app\native-1x.png`），
> 字锐利、画面完整；启动即 Integer 时自动 2× = 2560×1440（`startup-integer.png`）。
> 回归：`SettingsTabsTest 150/150`（构造 257ms）、`FirmwareCheckTest`、`TwoPlayerTest sms`、`AuditAssets` 全 PASS；
> 设置页在 300% 下布局正常（`screenshots\_scratch\settings-pm\ps3.png`）。
>
> **同轮补 8：设置页“改缩放却要求重载 ROM”修复** —— `FillCoreBox()` 初始填充时把每个机种的默认核心写进 `_coreSelections`，
> `MainForm` 又拿 `_coreSelections` 旧值比对新结果，导致**什么都没改也判定 `coreChanged`**，点确定弹“设置需要重新载入”；
> PS3 重载再失败（“核心无法加载这个 ROM”）。修法：`FillCoreBox` 只显示不写选择；`coreChanged` 改成和**实际在用的核心**比；
> 缩放类型确定后立即生效（Integer 还会顺手把窗口吸附到帧尺寸整数倍）。
> 自动化验证（`RETROTOOL_OPEN_SETTINGS=1` 自动开设置 + 点“确定”）：PS3 游戏上不再弹重载/加载失败。
>
> **同轮补 9：PS3 同一个 ROM 重载（Ctrl+R）修复** —— 之前“载入另一个 PS3 游戏”可以（实测 NFS MW → TLOU PKG 切换成功），
> 但**同一个 ISO 重载**必失败：旧核心在 RunLoop 结束时只放引用、不 unload，仍占着 ISO 文件句柄，新核心打开同一路径就被拒。
> 修法：PS3 在渲染线程收尾时先 `_core.UnloadGame()`（try/catch），只对 PS3 生效（Dolphin/Flycast 等不动，避免新收尾问题）。
> 实测：Ctrl+R 重载 NFS MW **不再弹“加载失败”**，标题保持、画面继续；PS3 关窗 soak `exit 0`；切换到另一个 PS3 游戏仍然正常。
> 回归：PSV PASS、WiiU 稳态 48.4fps（启动长帧导致严格 60fps 判定为 FAIL，非本次回归）、SettingsTabsTest 150/150、FirmwareCheckTest PASS。
>
> **同轮补 10：WiiU 商业游戏（光盘密钥库 + WUX/WUD→WUA 工具）** ——
> 把用户提供的 `Cemu Keys.txt`（5,396 行，**1,848 条 32 位密钥**，含 Wii U Common Key）装进
> `cores\NINTENDO_WII_U\bios\Cemu\keys.txt`；**Zelda WWHD 日版 .wux 直接跑起来**（Cemu 自动匹配 disc key，
> 截图 `screenshots\_scratch\wiiu-zelda2\t030.png`，约 16fps）。
> 缺 key 时：加载 .wux/.wud 失败会弹 **“缺少 WiiU 光盘密钥”**，填 32 位十六进制后自动追加进密钥库并重试一次（已验证提示出现）。
> **.wua 直接运行**（Cemu 原生支持）。
> 工具菜单新增 **“WiiU光盘解密…”**（`WiiUDecryptForm`）：选 .wux/.wud → .wua，先查密钥库，缺 key 提示先补；
> 转换后端是 `wuxrs.exe`（wux-rs，**GPL-3.0**，本地放在 `tools\bin\wuxrs.exe`，**不进 Git**，release 需自行放置或从源码构建）。
> 实测：Zelda WUX 2.65GB → **WUA 1,403.3MB，70.8 秒**；生成的 .wua 在 Cemu 里正常启动（约 16fps）。
> 注意：WUA/更新分区转换需要 keys.txt 里同时有 disc key 和 **Wii U Common Key**（当前文件里都有）。
>
> **同轮补 11：WiiU 密钥库独立成 `bios\key\keys.txt`** —— 按用户要求，唯一真源改为
> **`cores\NINTENDO_WII_U\bios\key\keys.txt`**（当前 5,396 行 / 1,848 条 key）。新增 `WiiUKeyLibrary`：
> `Ensure()`（首次从 Cemu 的 keys.txt 迁移）、`SyncToCemu()`（Cemu 只认 `bios\Cemu\keys.txt`，载入/转换前复制过去）、
> `CountKeys/HasAnyKey/Append`；所有读 key 的行为（缺 key 弹窗、解密工具的“识别到 N 条密钥”、FirmwareCheck 提示）都指向这个库。
> 验证：删掉 `bios\Cemu\keys.txt` 后载入 Zelda，会自动从库重建（5,396 行）并正常出画面；把库清空后载入，会弹“缺少 WiiU 光盘密钥”。
>
> **同轮补 12：补 key 的命名规则 + 解密工具自动补 key** ——
> 缺 key 弹窗写入的是库 `bios\key\keys.txt`，命名和原有条目统一：**`<32位key> # <游戏名>`**，
> 游戏名取 ROM 文件名（去扩展名），例如 `# Zelda no Densetsu - Kaze no Takuto HD (Japan)`；
> 同一 key 已在库里则不重复添加；`Append` 后立即同步给 Cemu。
> 已自动化验证：清空库 → 载入 Zelda → 弹框输入 32 位 key → 库尾出现 `# Zelda no Densetsu - Kaze no Takuto HD (Japan)`，`bios\Cemu\keys.txt` 同步出同一行。
> **解密工具**也接入：库为空时先弹框要 key；转换失败且日志像缺 key（`key/missing/none of the keys`）时，弹框补 key → 自动重试一次。
> 限制说明：WUX 是“压缩+加密”的盘，**拿到 key 之前读不出标题名/版本**（标题在加密的 meta 里），所以目前用文件名当注释；
> 转换成功后 wuxrs 会给出标题名（如 `Zelda no Densetsu - Kaze no Takuto HD (Japan).wua`），后续可用它回填注释；版本号暂未记录。
>
> **同轮补 13：无视 ROM 名穷举 + 补 key 后回填真实标题/地区/版本** ——
> 识别本来就是穷举：wux-rs `disc_key_of()` / Cemu 都是拿 key 解 sector 3+0x100 的 48 字节，正确 key 会把填充解成全零，与文件名无关。
> 实测 Cemu 扫全库：10 条全错 20ms，**1,848 条全错 89ms**（约 40µs/条；10 万条约 4s），所以“每次穷举”用户无感。
> 用户补 key 后：成功启动 WiiU 时解析 Cemu 的 `bios\Cemu\log.txt`（`Loaded title` 块）拿
> `TitleId / TitleVersion / TitleRegion` 和保存路径里的真实标题名，再用 `WiiUKeyLibrary.UpdateComment()` 把库注释改成
> `<真实标题> [<TitleId> <Region> v<Version>]`（并同步 Cemu keys.txt）。
> 实测解析 + 回填：`name="Zelda no Densetsu - Kaze no Takuto HD (Japan)" id=00050000-10143400 region=JP ver=0`，`update=True seen=True`。
> 解密工具：转换成功后用 wuxrs 生成的 `.wua` 文件名（真实标题+地区）回填注释；**版本号只有“加载过 Cemu”的路径能拿到**，纯转换路径暂不带版本。
>
> **同轮补 14：纯转换也补版本 + WiiU 设置页“导入密钥”窗口** ——
> **纯转换回填**：新增 `WiiUArchiveInfo`，直接读 `.wua`（ZArchive）尾部 footer 的 name table/file tree，取顶层
> `<titleid>_v<version>` 目录——**不启动 Cemu、不打开游戏窗口，纯后台解析**。转换成功后注释回填成
> `<真实标题> [<titleid> <region> v<version>]`。实测 Zelda WUA：`title_id=0005000010143400 version=0`。
> **导入密钥窗口**（设置 → WiiU → “导入密钥…”）：上方输入 32 位 key，直接入库存为**临时名 `未命名密钥 xxxxxxxx`**；
> 下方“从文档导入…”选择 keys.txt 类文档，逐行校验 32 位 hex——**不是密钥文档就拒绝**；只把 key 和注释里的名字
> 复制进我们的库（不拷贝原文件），没名字的同样用临时名；已存在同 key 且旧注释是临时名时用新名字替换。
> 密钥库不存在会自动创建；解密工具不再显示密钥库路径（只显示“已识别 N 条”），提示/说明也去掉了绝对路径。
> 实测导入：`added=3 named=2 skipped=2`（重复 key 与无效行被跳过）；`SettingsTabsTest 150/150`、`FirmwareCheckTest` PASS。
>
> **同轮补 15：导入文档的命名兼容** —— 别人的 keys.txt 注释不一定符合我们的命名规则：只有“像游戏名”的注释才采用，
> 其余一律用临时名 `未命名密钥 xxxxxxxx`。判定：长度 2–120、不含控制字符、不含 16+ 位连续 hex、至少 2 个字母、
> 且不以 key/title/disc/common/unknown/unnamed/nus/ticket/密钥/未命名 开头。
> 实测 6 条混合文档：`The Legend of Zelda: Breath of the Wild`、`Some Game EUR` 采用真名；
> `0005000010143400`、`title key 12345`、纯 key、`key_0005abcd` 全部落成临时名。
>
> **同轮补 16：WiiU 性能根因（音频守卫）与修复** ——
> 现象：Zelda 稳态只有 16.3fps、声音断续。`RETROTOOL_LOOP_DIAG=1` 记录到
> `run≈3–5ms wait≈0 guard≈900ms/s queue≈56–60ms`：**每帧 3ms 就跑完了，但音频守卫（60ms）
> 把一秒钟里的 0.9 秒都花在 Sleep 上**——Cemu 的音频队列常年在 60–90ms，`queue>60` 每帧触发 200×1ms 等待。
> 修复：WiiU 单独把 `audioGuardMs` 提到 **150ms**、`audioBaseMs` 提到 **64ms**（其它机种不动）。
> 结果（冷启动 40s Zelda WUX）：t≥30 稳态 **29.1–30.2fps、maxGap 34.2ms、longRuns=0、underrun 增量 0**；
> 40s 平均 27.7（被前 3s 着色器编译拖低），`RESULT: PASS`。Mutant Mudds 60.2fps。
> 启动阶段（0–10s）仍有 37 万采样 underrun（Cemu 编译着色器时 0fps，音频环被抽空），稳态后归零；
> 若启动那几秒声音仍怪，下一步就在“首帧前静音 + 稳定后淡入”上处理。
> 诊断开关（保留）：`RETROTOOL_WIIU_AUDIO_THREAD/DRAWDONE/LOG_AUDIO/QUANTUM`、`RETROTOOL_SKIP_HW_READBACK`、`RETROTOOL_AUDIO_GUARD`、`RETROTOOL_LOOP_DIAG`。
> 排除项：跳过 `glReadPixels`（`SkipHwReadback`）帧率不变（16.0→16.0）→ 回读不是瓶颈；GPU 利用率仅 0–27%（一次 95% 是着色器编译）→ 也不是 GPU 瓶颈。
>
> **WiiU 商业游戏（用户提供）**：`TestRoms\WiiU\Zelda no Densetsu - Kaze no Takuto HD (Japan).wux`（**2,713.3 MB**，加密 WUX）。
> Cemu 日志明确要求 **disc key**：`No disc key for ...wux. Put it beside the image as <name>.key, or add it to ...\Cemu\keys.txt`；
> 当前 `keys.txt` 只有示例键，**缺用户自己的密钥**，所以 `loaded=False`。`.wux` 平台识别已支持，拿到 `.key` 就能直接测。
> **BIOS 补齐**：GB/GBC/SGB（256/2,304/256 B）装进 `cores\NINTENDO_GAME_BOY\bios\`，GBC 启动出现 GAME BOY logo
> （`screenshots\gbc-bios\t010.png`）；FDS `disksys.rom`（8 KB）装进 `cores\NINTENDO_ENTERTAINMENT_SYSTEM\bios\`；
> `AuditAssets` 可选 BIOS 未装 = **0**。NGPC BIOS 仍空（HLE 已能跑）。
> **回读路径优化**：`GlHost` 新增 `ReadPixelsFromBgra`（GL_BGRA 直接对齐 `Format32bppRgb`，整行 memcpy），
> 去掉每帧 `glFinish` 和 92 万像素的托管换序——Cemu 1280×720 从 **16.8fps → 47.5fps**，PSV/PS2 画面仍正确。
> **WiiU renderer 实验**：把 `cemu_gpu_api=OpenGL` 真正下发（之前 config 覆盖会被 `ApplyLinkOptions` 清掉）实测 **41.3fps**，
> 低于默认 Vulkan 的 **47.5～48.5fps**，已回退——WiiU 保持 Cemu 默认 Vulkan + 前端 GL 回读。
> **FF13 Trial**：公开的《Final Fantasy XIII Trial [BLJX 94005]》ISO **4,959.5 MB** 正在下载（已 ~1.55 GB），
> 下完用它做“真实蓝光体量”的 PS3 测试（PS3 的 Vulkan 根因已定位，预期仍无画面，但能把证据补齐）。
> **WiiU 提示修正**：解密 Loadiine 内容（`.rpx/.elf/.wuhb/.rpl`）不再挂“缺WiiU keys”标题提示；实测 Mutant Mudds 标题栏干净、画面正常。
> **FF13 下载受阻**：archive.org 全部 ia 节点 TCP 443 超时（18:20 起），已下 **1,874.1 MB** 保留在 `notes\_dl\ff13-trial.iso`，
> 网络恢复后用 `curl.exe -L -C - -o notes\_dl\ff13-trial.iso "<url>"` 续传即可。
> **X360**：换 CoD2 Demo（297 MB zip → `default.xex`）后 Xenia `loaded=True` 但核心空转、**`bmp=(null)`**（不产帧），
> Vulkan/OpenGL/`wait_for_frame` 都试过，**未 PASS**；300 MB Demo 已删，避免项目变大。
> PSV 用 **NFSSE 原生 port**（MIT 免费）+ NFS SE 测试数据跑到 `ROAD & TRACK` 正片菜单：
> **avg_fps 60.0 / avg_paint 59.2 / 0 掉帧**、按键可用（`screenshots\psv-game\t020.png`）——**PSV 真实游戏 PASS**。
> PS3 用同一份内容：PKG 自动安装、游戏启动、主窗口 **62.1fps / 0 长帧**，但 **HW FBO 回读画面损坏**
> （`screenshots\ps3-rendering-issue\t020.png`；`bmp=320x240` vs `av=1280x720`，OpenGL/Vulkan/MSAA resolve/FBO0 都试过）
> ——**未 PASS，下一轮首要修**。顺带修掉 **RPCS3 关窗必崩**（`~manual_typemap` fatal）：PS3 加入 DC/Dolphin 的
> “SaveSram 后 TerminateProcess”，实测 exit 0。Wii U 仍缺有效 keys（HBL RPX 加载后 0xC0000005），
> X360 的 XBLA 是 STFS 容器（libretro 只吃 .xex/.iso），都还缺可加载内容。
>
> **上一轮（第八十九轮，2026-11-30）：Xbox 硬盘镜像移出 cores\ + 设置页生成/压缩** ——
> `xbox_hdd.qcow2` 从 `cores\MICROSOFT_XBOX\bios\xemu\` **改名搬**到 `saves\MICROSOFT_XBOX\hdd\`（同盘 rename，不复制），
> 载入时用 xemu 的隐藏选项 `xemu_hdd_path` 直接指绝对路径（必须在 `ApplyPlatformOptions()` 里下发，见 3.10 §3.3c）。
> 设置 → Xbox 新增 **新建硬盘镜像…**（规格：官方 Dashboard 8 GB / 空白 8~64 GB；由 `tools\bin\XboxHddGen.exe`
> 子进程让 xemu 自己写出，实测 8 GB 虚拟容量、**1.6 MB** 实际占用、DoA3 真机 59.9fps）、
> **清理缓存并压缩**（xemu trim：清空 X/Y/Z 并重写，**1,033,175,040 B → 5,701,632 B**，Dashboard/C/E 保留，
> trim 后 DoA3 60.0fps PASS）、**打开硬盘文件夹**。HDD 缺失时首次载入由核心自动生成（1.8 MB、无 cores 残留）。
> 回归：`XboxHddTest` / `XboxHddUiSmoke` / `SettingsTabsTest 149/149` / `AuditAssets PASS`；
> 截图 `screenshots\settings-xbox\`、`screenshots\xbox-hdd-gen\`、`screenshots\xbox-hdd-trimmed\`。
> 项目净减约 **981 MB**（cores 1,786.6→800.3 MB，saves +5.4 MB）；985 MB 原始镜像备份在项目外
> `C:\Users\wxj85\Desktop\RetroTool-backups\xbox-hdd-pretrim-20261130_073343.qcow2`（确认后可删）。
>
> **Git 同步：`TT-Emulator-Repo` master 提交 `d4b030c`（2026-11-30，WiiU 解密内容画面 PASS + BIOS 补齐 + HW 回读 BGRA/去 glFinish + PS3/X360 诊断 + 交接档/清单同步；构建 796,672 B）。**
> **新增机种/核心前必读：`handover/7-新增机种与核心接入.md`** —— 里面有“这个核心是否需要 BIOS 子目录镜像”的判断步骤、登记清单和验收清单；以后 DSH 接新机种/新核心按这份 SOP 做，不要凭感觉。
> **本会话新增/修复摘要（详细见第二十三～七十三轮）**：
> - **存储布局重构（第四十四轮）**：`cores\<机种全称>\core|bios`、`saves\<机种全称>\…`；PS/SS/PCE-CD 单卡文件，PSP/3DS 整机目录；多份存档用户选择并写回选中文件；旧数据已迁移（备份在 `notes\backups\storage-*`）。详见 [4-存储布局.md](handover/4-存储布局.md)。
> - **NDS 竖屏双方向**（CW/CCW），分离式/贴合/自由双窗口三种呈现都保留，切换即时生效；
> - NDS 双窗口默认上下排列（主上/下下，4px），竖屏左右排列按**游戏画面顶边**对齐、不加 TopInset 黑边；
> - NDS 横竖屏**不记忆**（默认横屏），呈现方式只在设置里手动改时记忆；关闭下屏不覆盖呈现偏好；
> - NDS 竖屏主屏左右黑边修复：主窗口最小宽度阻挡时改为**补高**而不是硬压宽度；
> - NDS 联机误点/关闭 2P 后，自动撤销联机分屏、恢复默认上下双窗口；
> - **3DS 竖屏**：上屏 400×240、下屏 320×240 物理比例不同，旋转后按真机比例**横中线对齐**；
>   支持单窗口/双窗口、CW/CCW；横竖屏不记忆，双窗口偏好 `threeddual` 独立记忆；
> - 系统设置冷启动：第二十五轮 4.4s → 0.3s（11 机种时代）；第八十六轮 27 机种/65 DLL 重新做到
>   设置页 ctor 0.61~0.69s、按 F1 到可见 ~0.75s；**只有第一次启动扫描核心**，之后打开只读缓存，
>   新核心/BIOS 用设置页底部“刷新核心/BIOS”按钮手动刷新（见第八十六轮）；
> - 根目录隐藏 GUID 临时 exe 已按版本归档；验收根目录必须 `Get-ChildItem -Force`。
> - **SS（世嘉土星）接入**（2026-11-29 第三十八轮）：Beetle Saturn 核心 + `system\sega_101.bin`/`mpr-17933.bin`；
>   `.cue/.iso/.ccd/.m3u`（`.chd` 先转 CUE），`.mdx` 打开时先问是否转换；真实主窗口跑《恶魔城月下夜想曲》日版
>   **59.8fps / 0 长帧**、到标题与存档选择；1P/2P、即时存档、倒带快照、32KB 后备内存、设置页都验过；
>   一键 `tools\SsAcceptance.ps1` PASS。详见 [3.8-SS.md](handover/3.8-SS.md)。
> - **N64 接入 + NGC/Wii 接入**（2026-11-29 第七十四轮）：N64 用 Mupen64Plus-Next（备用 ParaLLEl N64）+
>   **Angrylion 软件渲染**（`mupen64plus-rdp-plugin=angrylion`），《恶魔城默示录外传》日版真实主窗口
>   **avg_fps 59.8 / maxGap 17.2 ms / 0 长帧**，4:3 画面、即时存档 16.8 MB；**倒带关闭**（序列化 ~100 ms/次，
>   开着会掉到 55fps + 每秒 100 ms 长帧）。
>   NGC/Wii 用 Dolphin 核心 + 随附 `cores\NINTENDO_GAMECUBE\bios\dolphin-emu\Sys`（2,283 文件 / 5.33 MB）：
>   **NGC《仙乐传说》汉化 Disc 1 真实主窗口 22 秒 avg_fps 60.0 / maxGap 17.3 ms / 0 长帧**（开场动画）；
>   **Wii《黄昏公主》日版 25 秒**安全带提示 → A 键 → 开场骑马画面，常态 59~60fps、中途 1 次约 1 秒读盘停顿。
>   已知：Dolphin 对 **Swiss homebrew** 会在第 96 帧（约 1.6 s）100% CPU 空转卡死（真实游戏没有）；
>   NGC/Wii 关窗用 TerminateProcess（Dolphin teardown 会崩 nvoglv64），存档由核心先落盘。
>   另修掉一个框架级坑：**mupen/Dolphin 必须在“将来跑 retro_run”的线程上 init/load**，
>   否则 mupen 直接 0xC0000005（libco 跨线程）；N64/GC/Wii 因此改成“渲染线程启动时先建核心”。
> - **N64/GC/Wii 第二轮（同日晚）**：N64 1P/2P（`TwoPlayerTest n64` PASS）；NGC 1P/2P + **3P/4P 端口 2/3 通路**
>   （`TwoPlayerTest gc` PASS，手柄走 XInput 2/3）；**NGC 双盘换盘已验**（F9 → 标题“换到第 2/2 张盘”，
>   游戏出现“正在检查光盘”）；**Wii 红外指针已接**（`dolphin_ir_mode=2` + 鼠标 → `RETRO_DEVICE_POINTER`，
>   核心 150 帧查询 pointer 1,700 次）；Wii 90 秒长测 `avg_fps=59.8`，偶发 70~141 ms 停顿（非周期），
>   `fast_disc_speed` 反而更差（996 ms/10 次 vs 338 ms/4 次），保持默认关闭；
>   **N64 GLideN64 三次尝试均失败**（第 43~44 帧堆损坏 0xC0000374 / ThreadedRenderer 第 2 帧阻塞 /
>   load 内联建上下文死锁），继续用软件渲染。
>   详见 [3.9-N64-GC-Wii.md](handover/3.9-N64-GC-Wii.md)。
> - **PS2 / Xbox（初代）接入**（2026-11-29 第七十五轮）：
>   **PS2 ✅ 真实游戏跑通**——PCSX2（ParaLLEl PS2，备用 Play!）+ 4 MB BIOS（scph39001/50003/10000）；
>   用户提供的《恶魔城 无罪者的叹息》日版 `.mdx` 经内置转换器转 CUE/BIN（数据轨 1,483,184 扇区 MODE1/2048，
>   bin 3,037,560,832 B），真实主窗口 40 秒 **avg_fps 59.8 / maxGap 17.2 ms / 长帧 0**，过 BIOS 到开场旁白；
>   倒带关闭（状态 46.5 MB）。
>   **Xbox ✅ 真实游戏跑通（2026-11-29 第八十轮）**——用户给了 1.03 GB 带 dashboard 的 HDD 和
>   《Dead or Alive 3》体验版 redump ISO（7,825,162,240 B，XDVDFS 魔数在 `0x18310000`）。
>   前端对 >4 GB 的 `.iso` 加了最多 512 MB 的深层扫描（约 1.5 s）；
>   xemu 用 `offset=405798912` 挂载后正常启动，真实主窗口 40 秒
>   **avg_fps 59.9 / maxGap 41.8 ms / 长帧 1，PASS**，截图 `screenshots\xbox-soak\t040.png`。
>   之前“纯深蓝”是因为没有可启动内容，不是 HDD/BIOS/渲染问题。
>   **DC 真实游戏已启动，记忆卡已接入，性能已修（2026-11-29 第八十一/八十六轮）**：
>   卡文件 `saves\SEGA_DREAMCAST\memorycard1.vmu`（128 KB）↔ `cores\SEGA_DREAMCAST\bios\dc\vmu_save_A1.bin`
>   自动同步；**设置 → DC 页新增“记忆卡（A1 扩展槽）”**：下拉选卡/浏览插入/新建空卡/打开管理器
>   （截图 `screenshots\dc-settings.png`），核心下发 `reicast_device_port1_slot1=VMU`；
>   记忆卡管理器支持 `*.vmu`（按根块 0x55 与 PS1 的 `MC` 区分），块/文件信息用 `tools\dcvmu-tool.exe`，
>   新建空卡用 `tools\vmu-blank.bin`（实测删掉 system 卡后能自动复制过去）。
>   **真 BIOS 已验证（第八十二轮）**：用户 `FlyCast\data` 的 `dc_boot.bin`（MD5 `E10C53C2F8B90BAB96EAD2D368858623`）
>   和 `dc_flash.bin`（MD5 `0A93F7940C455905BEA6E392DFDE92A4`）都能用；Flycast 只认 `bios\dc\` 子目录，
>   前端现在自动镜像（实测删掉子目录后可补回），真实主窗口能看到 DC 红螺旋开机 logo
>   （`screenshots\dc-mirror\t010.png`）。
>   `dc_flash_wb.bin` 可选、`dc_nvmem.bin` 核心自生成、`fsca-table.bin` 是 NAOMI 用的。
>   **VMU 已修（2026-11-29 第八十六轮）**：游戏不再提示“需要 11 格空卡”，能正常进游戏并写卡。
>   根因两条：① **Flycast 只有在 4 个手柄端口都被 front-end 初始化过之后**才会执行
>   `update_variables(false)` 解析扩展槽选项（`reicast_device_portN_slot1=VMU`）；前端原来只设端口 0，
>   扩展槽永远是 None → VMU 设备根本没创建（证据：`bios\dc\vmu_save_B1.bin` 从不生成、A1 mtime 不变）。
>   现在 `LibretroCore.SetupControllerPorts` 对 DC 设 0/1=JOYPAD、2/3=NONE（RetroArch 同做法）。
>   ② `tools\vmu-blank.bin` 是**畸形空白卡**：根块 0x1FE00 有 0x55，但媒体信息 0x1FE40 的 u16=0x0000
>   （Flycast 判“未格式化”的分支），游戏看到的是坏卡/0 格。已换成 Flycast 自带 `vmu_default`
>   解压出的合法空白卡（并内嵌 274 B zlib 兜底），`DcVmuTool.IsFormatted` 也改为同时校验
>   0x1FE40 == 0x00FF；坏卡会被自动重建。
>   实测：`screenshots\dc-vmu-test6\t015.png`（内容警告）/`t020.png`（Sofdec logo），
>   A1 mtime 被游戏更新、关窗后 `memorycard1.vmu` 与 A1 哈希一致（回写成功）；
>   删掉全部卡后重跑自动新建合法卡（`dc-vmu-new`）；把 0x1FE40 清零模拟坏卡后重跑自动修复（`dc-vmu-invalid`）。
>   注：2P 端口会额外生成 `bios\dc\vmu_save_B1.bin`（未纳入前端卡管理器）。
> - **记忆卡管理器独立 + 300% DPI（第八十七轮，2026-11-29）**：按用户要求从设置搬到 `工具 → 记忆卡管理器…`，
>   功能重做为“打开任意卡 → 自动识别机种 → 列出存档/缩略图/占用状态 → 导出/导入/复制/删除”。
>   识别：PS1（128KB+`MC`）、Saturn（`BackUpRam Format`，32KB~4MB）、DC VMU（128KB+0x1FE00=0x55）、
>   PCE CD（2KB）、PS2（8MB）；未知卡也可整卡备份。缩略图：PS1 用首块 0x60 CLUT + 0x80 的 4bpp 帧渲染
>   （`Ps1Card.IconBitmap`），DC 用 `dcvmu-tool --icons` 导 PNG。操作：导出（.mcs/.BUP/.DCI 或 VMI+VMS）、
>   导入、复制到另一张卡（同机种/目标占用校验）、删除（PS1/Saturn 新增 `DeleteSave`，DC 用 `--remove`）、
>   整卡备份/恢复/新建；写前自动 `.bak_时间戳`。
>   **占用检测**：新增 `CardUsage` 进程内登记表，载入游戏时 Mark（PS1/Saturn/PCE/DC 全局卡），关窗 Clear；
>   管理器打开正在用的卡 → 红色“只读模式：正在被 XX 核心 使用”，只允许导出/整卡备份；
>   另外用 `FileShare.None` 探测外部占用（别的模拟器/工具开着这张卡）→ “文件正被其他程序占用”只读。
>   **300% DPI**：整窗按 96 DPI 布局 + `Dpi.ScaleForm`，列宽按客户区百分比分配（原来固定 720×480 硬坐标，
>   300% 下全挤在一起）；实测 dpi=3 窗口 2620×1886，按钮/列全部可见
>   （`screenshots\memcard-dc-dpi.png`、`memcard-ps1-dpi.png`、`memcard-ro-dpi.png`、`memcard-ss-dpi.png`），
>   真实 exe 打开同一窗口无崩溃（`screenshots\memcard-real-app.png`）。
>   数据结构回归 `tools\bin\MemCardTest.exe`：PS1 导入/列表/图标/导出/复制/删除、Saturn 列表/导出/删除、
>   DC 注入/列表/导出 DCI/删除/导入/新建空白卡、CardUsage —— **ALL PASS**。
> - **PS2 记忆卡按游戏拆分 + 槽位（第八十七轮补，2026-11-29）**：PS2 卡不是 PS1 那套 15×8KB 目录，
>   而是 PCSX2 的 **McFS**（512 B 页 + 16 B ECC，2 页/簇，FAT 两级间接；整卡文件 8650752 B）。
>   新增 `src\Ps2Card.cs`：解析存档目录（`BASLUS-xxxxx` = 目录，含 icon.sys/图标/游戏数据）、
>   **整卡重建写入**（FAT/目录/超级块/ECC 全部重排，存档目录项原样保留）、ECC（全零块 = `77 7F 7F`）。
>   管理器：PS2 卡可列出存档、导出 ZIP（解压即目录）、导入 ZIP、删除、复制到另一张卡、新建格式化空卡。
>   前端：设置 → PS2 新增**槽 1/2**（`saves\SONY_PLAYSTATION_2\memorycard1/2.ps2`、插入卡、新建空卡、
>   状态“N 个存档 / N 个文件 / 含 ECC”）；载入前同步到
>   `cores\SONY_PLAYSTATION_2\bios\pcsx2\memcards\Mcd001/002.ps2`，退出（SaveSram + 核心 Dispose 后）回写；
>   首次接管：core 目录里已格式化的 PCSX2 卡自动迁到 saves\，未格式化(全 0xFF)则新建格式化空卡。
>   验证：`tools\bin\Ps2CardTest.exe`（空卡/双存档往返/纯数据/ECC 已知值/几何 8192-41-8135-IFC8）**ALL PASS**；
>   真实 Castlevania LoI 60fps 跑 40s、卡保持可解析；`screenshots\settings-ps2-dpi.png` 槽位在 300% 下完整可见；
>   测试用的假存档已清掉，两个槽位现在是格式化空卡。
>   **PS2 缩略图（第八十七轮补）**：`src\Ps2Icon.cs` 解析 `icon.sys` + 3D 图标（128×128 TIM BGR555，
>   RLE 可选），管理器列表/预览显示；回归 `tools\bin\Ps2IconTest.exe`（未压缩/RLE）ALL PASS。
>   限制：游戏内“存档点实际存档”还没走到（验证到进游戏 + 卡往返）。
> - **统一单存档容器 `.rtsave`（第八十七轮补，2026-11-29）**：之前各机种导出格式不统一
>   （PS1 `.mcs`、Saturn `.BUP`、DC `.dci`/`.vmi+.vms`、PS2 `.zip`）。现在管理器默认导出
>   **`.rtsave`**（512 B 头 + Deflate payload）：头部含 magic `RTSAVE01`、版本、**主机类型**（1 PS1/2 Saturn/
>   3 DC VMU/4 PS2/5 PCE）、压缩方式、payload 类型（原生单文件 / PS2 文件集）、原始长度、CRC32、时间、
>   存档名、来源卡名；导入时按主机类型校验，**类型不匹配直接拒绝**（“这是 PS2 存档，当前打开的是 PS1 卡”）。
>   原有原生格式仍作为“第二选项”保留（导出对话框第二个过滤器；导入也接受原生文件），不丢兼容性。
>   回归 `tools\bin\SaveContainerTest.exe`：PS1 .rtsave 往返再导入空卡、PS2 文件集往返、Deflate、坏数据 CRC 拒绝、
>   主机类型/名称/时间/来源卡字段 —— **ALL PASS**。
> - **PCE CD 单存档（第八十七轮补，2026-11-29）**：PCE 的 2 KB BRAM 有标准目录（`HUBM` 头 + 条目：
>   size / checksum / 12 B 名字（u16 ID + 10 ASCII）/ 数据 / 2 B 尾）。新增 `src\PceCard.cs`：
>   列出 / 追加（重算 checksum、更新空位指针）/ 删除（重建）/ 新建空白 BRAM；管理器 PCE 卡可导出
>   `.rtsave`、导入、删除、复制到另一张 BRAM。回归 `tools\bin\PceCardTest.exe` ALL PASS
>   （空卡/追加/校验/删除/两条目）；管理器截图 `screenshots\memcard-pce-dpi.png`。
>   边界：条目没有时间戳/缩略图；原生 BRAM 没有单存档标准，导入原生仍走整卡恢复。
> - **核心/BIOS 管理（第八十八轮，2026-11-29）**：以前只有“添加 BIOS”，核心只能手工放。
>   现在每个机种页都有 **添加核心… / 打开核心文件夹 / 打开 BIOS 文件夹**；Xbox 页补了“添加 BIOS…”。
>   1) 添加核心：任意文件名，先按内容识别（`library_name`/`version`）；设置页可能在游戏运行中打开，
>   所以走 `tools\bin\CoreInfoProbe.exe` **子进程**探测，绝不在本进程 LoadLibrary（RPCS3 等会 fatal）。
>   mGBA（GB/GBC）与 Genesis Plus GX（MD/GG/SMS）做了别名兼容；识别成功后复制成规范名
>   `cores\<机种>\core\<CoreFiles[0]>.dll`，旧核心先 `.bak_时间戳`。
>   2) BIOS 镜像改为**临时目录 + 清单**：清单 `cores\.bios-mirror.txt` 在复制**之前**写入，
>   记录本程序复制到 `bios\dc\`、`bios\pcsx2\bios\`、`bios\keropi\`、`bios\xemu\` 的文件；
>   启动、退出、换游戏都按清单清理。只删清单里的文件，`dc_nvmem`/VMU、PCSX2 的 `.nvm/.mec`/memcards、
>   X68000 的 `sram.dat/config`、xemu 的 `xbox_hdd.qcow2`/eeprom 都保留。
>   崩溃/断电时清单留在磁盘上，**下次启动先清**（实测：强杀进程后重启，子目录 BIOS 被清、根目录保留）。
>   **多开**：每进程一份清单 `cores\.bios-mirror-<pid>.txt`，头部记 PID + 进程启动时间（防 PID 复用）；
>   启动只清“进程已不在”的清单，退出只清自己的；删除前跳过其他**活实例**引用的文件。
>   实测：两个进程同时镜像同一 BIOS 时，先退出的不会删掉另一个正在用的文件；另一个退出/被杀后再清。
>   3) 槽位匹配重写：文件名归一化（去 `-_`/空格、大小写）**精确匹配** → 长 Id 关键字 → 大小；
>   同尺寸多解时弹窗让用户选槽位，不再静默落到第一个。修掉 SGB→GB、MSX2/2+→MSX、mpr-17933→sega_101、
>   SCPH-5501→scph5500、dc_flash_wb→dc_flash、iplrom30→iplrom 等串位；补了 dc_flash_wb、X68000 的
>   iplrom30/co/xv/xvi、rom30、SCSI ROM、MSX2EXT/2PEXT、PS1 psxonpsp660 等可选槽。
>   4) 旧文案 `system\...` 全部改成 `cores\<机种>\bios\...`（设置页帮助、缺 BIOS 弹窗、成功提示），
>   修掉 `biosdisksys.rom`/`biossyscard3.pce` 两处笔误；Xbox 状态同时看根目录。
>   证据：DC/PS2 真实游戏跑起+关窗后子目录 BIOS 被清、NVME/VMU/memcards 保留；强杀→重启清理通过；
>   `screenshots\settings-dc-buttons.png` / `settings-gbc-buttons.png` / `settings-ps2-buttons.png` /
>   `settings-xbox-buttons.png`（300% 无重叠）；`DcSettingsOpenTest` 游戏运行中开设置 758ms PASS。
> - **DC 性能修复（第八十六轮，2026-11-29）**：根因两条，都已修，真实游戏 3 分钟长跑稳定
>   **60fps 段 59.9 / maxGap 17.8ms，30fps 段 29.4~29.5 / maxGap 34.5ms**；
>   音频稳态 **1.003~1.005 倍实时**（整段 dump 的 1.04 是启动+BIOS→游戏切模式的补偿，不是时钟漂移），
>   音频队列 22~59ms、稳态欠载 0/丢样 0、Guard 命中 0。
>   ① **倒带快照**：Flycast 状态 36 MB，serialize 19ms + Deflate 157ms，原来每 12 帧（≈0.36s）在渲染线程同步做，
>   每 0.36s 卡 180ms → 33fps 且整机变慢（实测游戏只跑到 0.73 倍实时）。现在 DC 与 PS/SS/NDS/3DS/PSP 一样
>   **压缩交给后台线程**，快照 1/s，并用两块 36MB 缓冲区轮换（`SerializeInto`）避免每秒 36MB 的 LOH GC；
>   ② **30fps 游戏排帧**：RE:CV 过 BIOS 后核心把 `timing.fps` 报成 29.97（`reicast_detect_vsync_swap_interval=enabled`），
>   旧版 RunLoop 只在启动读一次 fps，仍按 60Hz 调用 → 游戏/音频 2 倍速、每 240ms 丢音频。
>   现在 RunLoop 每帧核对 `timing.fps` 并重排帧。附带修掉两个真 bug：`ApplyRewindFor` 用 `TryGetValue(id, out on)`
>   把“没存过设置”的机种倒带静默关掉；`_rewindEnabled` 之前根本没被 `AddSnapshotLocked` 读取。
>   倒带回归 `tools\bin\DcRewindTest.exe` PASS（10 张快照、回退 59 帧、步进、取消、恢复 30fps），
>   倒带/即时存档的状态操作改走渲染线程（Flycast 的 unserialize 会碰 GL，UI 线程直接调会崩）。
> - **游戏运行中打开系统设置 / 关窗崩溃（第八十六轮，2026-11-29，已修）**：用户实测点“系统设置”就崩。
>   根因：设置页扫描核心时对 `rpcs3_libretro.dll` 等“框架型”核心做 `LoadLibrary`，和已经初始化的核心
>   同进程时 RPCS3 直接打 `RPCS3(libretro) fatal error: SetUnhandledExceptionFilter() failed.` 并 0xC0000005。
>   修法：`LibretroCore.ActiveCoreLoaded` 标记 + RPCS3/Cemu/Xenia/Vita3K 这四类在游戏运行中改走
>   `tools\bin\CoreInfoProbe.exe` 子进程探测，本进程绝不加载。回归 `tools\bin\DcSettingsOpenTest.exe`
>   （DC 跑着时构造设置页）**814ms 打开、无 fatal、进程存活**；真实 exe 按 F1 开设置再关窗
>   **exit code 0、无崩溃事件**。
>   另修：**DC 关窗必崩 0xC0020001（KERNELBASE，Flycast 退出收尾）** —— 现在 `SaveSram`（含 VMU 回写）之后
>   直接 TerminateProcess，和 GC/Wii 同一策略；实测关窗 exit 0、`memorycard1.vmu` 已落盘。
> - **设置页打开慢（第八十六轮，用户反馈“又几秒了”，已修）**：上一轮（第二十五轮）的 0.3s 是
>   ~11 个机种 / ~40 个小 DLL 时代的数字；现在 27 个机种 + 65 个 DLL（含 108MB RPCS3、67MB FBNeo、
>   41MB xemu），每次新进程第一次打开设置都要 `LoadLibrary` 65 个 DLL 读版本 → ctor **1.5s**。
>   **最终方案（按用户要求）**：
>   1. 核心信息缓存**落盘** `config\core-info-cache.tsv`（stamp = 文件大小|mtime，核心换 DLL 自动失效）；
>   2. **只有第一次启动**会扫描：`Program.Main` 在 `new MainForm` 之前、缓存文件不存在时预扫一次
>      （~0.9s，仅一次，干净进程里顺序安全）；
>   3. **设置页普通打开只读缓存**：`ScanCores(id, false)` / `CoreSummaryCached()`，缓存里没有的核心
>      显示“（核心列表未读取：点刷新核心/BIOS）”，**绝不 LoadLibrary 新核心**；
>   4. 设置页底部新增 **“刷新核心/BIOS”** 按钮：强制清缓存 → 重扫 65 个核心（~1.4s）→ 写回缓存 →
>      就地刷新左侧导航核心版本、各机种核心下拉、各页 BIOS 状态文字；游戏运行中点击也安全
>      （RPCS3 等仍走子进程）。
>   实测：有缓存打开 ctor **0.61~0.69s**、按 F1 到可见 ~0.75s；**没有缓存文件时打开仍是 0.68s**
>   （不扫描，显示刷新提示）；点刷新 1.37s、写回 65 条；首次启动到游戏窗口 1.47s（含预扫）、之后 0.37s。
>   `SettingsTabsTest` 149/149 PASS。回归工具 `tools\bin\SettingsOpenTiming.exe [次数] [refresh]`、
>   `tools\bin\SettingsFullShot.exe`；设置页分阶段耗时 `RETROTOOL_SETTINGS_TRACE=1` → `notes\settings-trace.log`。
>   详见 [1-前端与框架 §4.0.5](handover/1-前端与框架.md)。
>   详见 [3.11-MSX-X68000-NeoGeo-GG-SMS-NGPC.md §3.5](handover/3.11-MSX-X68000-NeoGeo-GG-SMS-NGPC.md) 与
>   [1-前端与框架.md §4.0.4](handover/1-前端与框架.md)，证据 `notes\dc-accept.txt`、`notes\perf.log`、
>   `notes\dc-180s-fixed.txt`、`screenshots\dc-accept\`。
> - **资产审计（第八十三轮，PASS）**：用户定规矩“所有用过的核心/BIOS 必须物理放在项目内，不许外链”，
>   新增 `tools\AuditAssets.ps1`：主核心缺失 0、备用/别名缺失 0、必需 BIOS 缺失 0、指向项目外的链接 0、
>   源码外部绝对路径 0；8 个 `tools\bin\*` 链接都指向项目自身；Xbox BIOS 增加根目录↔`xemu\` 双向镜像。
>   **本轮补装**：`citra`/`nestopia`/`yabause`/`kronos`/`openmsx`/`fbalpha2012_neogeo` 六个候选核心，
>   以及 GBA `gba_bios.bin`、NDS `bios7/bios9/firmware`（从本机副本复制进项目）；
>   `beetle_pce`/`saturn` 上游不存在已从候选表删除；GB/FDS 可选 BIOS 与 X68000 待补 BIOS 都放了 README。
>   详见 [资产审计.md](handover/资产审计.md)。
> - **X68000 CD 核心改造：技术准备完成（第八十四轮）**：用 w64devkit（GCC 16.2）已成功基线编译
>   px68k 源码（`px68k_libretro.dll` 4,639,947 B，CoreInfoProbe 认 `PX68K 0.15+`）；
>   确认 `libretro.c` 的 `CDROM_Init()` 被 `#if 0` 关掉、仓库无 cdrom.c，
>   且 `x68k/scsi.c` 注明“SCSI 启动不支持”；已拿到 WinX68k 的 `win32/cdrom.c`（SCSI IOCS 命令层）作为移植参考。
>   路线 A：SCSI IOCS + 虚拟 CD 设备（cue/bin 后端）；路线 B：内置 0xE96000 CD 控制器。
>   等 `cgrom.dat`/SCSI ROM/软盘版游戏后开工。详见
>   [3.13-X68000-CD核心改造-技术准备.md](handover/3.13-X68000-CD核心改造-技术准备.md)。
>   性能：主窗口 28.8~29.9fps（长帧 16~26/10s），核心级同一 cue 368fps；
>   `RETROTOOL_LOOP_DIAG=1` 显示主窗口 `retro_run` 15~35ms/帧，关掉回读/音频/绘制/输入/选项/线程均无改善，
>   去掉排帧（`RETROTOOL_NO_PACE=1`）能到 48~51fps。下一步做同进程最小复现对比。
>   **X68000 ✅ 真实游戏跑通（2026-11-29 第八十五轮）**：用户补齐 `Iplrom.dat`（MD5 `7fd4caab…`）、
>   `Iplrom30.dat`（可选）、`Cgrom.dat`（768 KB，`cb0a5cfc…`），全部校验通过，放进
>   `cores\SHARP_X68000\bios\` 与 `bios\keropi\`（PX68K 只认 `keropi\`，前端已自动镜像）。
>   《悪魔城ドラキュラ》（1993 Konami）两张 `.dim` + m3u 已解压到 `TestRoms\X68000\AkumajouDracula\`；
>   修了检测 bug（`.dim` 之前不认、m3u 会被判成 SS）：现在 `platform=X68000 tab=x68000`。
>   核心级启动到“音楽設定モード”并可用 RetroPad 输入进入游戏（`_scratch\x68k-dracula2.png`）；
>   真实主窗口 15 秒 **avg_fps 52.0 / maxGap 59.7 ms / PASS**（`screenshots\x68k-dracula2\t015.png`）。
>   **CD 版仍不支持**：px68k 只支持 FDD/HDD 镜像，`.cue` 不挂载；CD 改造计划见
>   [3.13-X68000-CD核心改造-技术准备.md](handover/3.13-X68000-CD核心改造-技术准备.md)。
>   **Human68k 启动盘已验证**：`Human 68k v3.02 with WINDVR.dim` 能启动到 `A>` 提示
>   （截图 `_scratch\human68k.png`），说明 BIOS+软盘+OS 链路通；**SCSIINROM.DAT/SCSIEXROM.DAT 是
>   X68000 内置/外置 SCSI 接口的固件**（SCSI BIOS/IOCS），CD 版游戏要从 SCSI CD 启动就需要它们，
>   用户还没找到——不急着要，先用软盘游戏验证。
> - **其余机种接入**（2026-11-29 第七十六轮）：
>   **MSX ✅ 真实游戏**（fMSX，《合金装备 2 汉化》`avg_fps 60.0 / maxGap 17.1ms / 0 长帧`）；
>   **NEOGEO ✅ 真实游戏**（FBNeo，NeoGeo CD《新说 侍魂 武士道列传》中文版 `avg_fps 59.5 / maxGap 33ms`；
>   FBNeo 需要 cue 以 `neocd_` 开头，前端自动生成轻量副本）；
>   **GG / SMS（Mark III）✅ 接线**（共用 Genesis Plus GX，本机无 ROM 未跑游戏）；
>   **NGPC ✅ 接线**（Beetle NeoPop，无 ROM 未跑）；**X68000 🚧 接线**（PX68K，缺 `iplrom.dat/cgrom.dat`，
>   已做缺文件提示）；
>   **Wii U / PS3 / Xbox 360 / PSV 🚧 第一版接线**：Cemu / RPCS3 / Xenia-edge / Vita3K 核心都已装，
>   识别/按键/设置页/渲染线程 init 已通，Cemu（GL 4.5，1280×720）、Xenia（GL 3.3，1280×720）、
>   Vita3K（960×544）能建上下文；**没有游戏和固件**，未进游戏。设置页现在 27 个选项卡。
>   **DC（Dreamcast）🚧 接线**：Flycast 核心（22,790,144 B）+ `.gdi/.cdi` 识别 + 无 BIOS 自动 HLE；
>   本机无 DC 游戏/BIOS，假 gdi 实测优雅失败（`Cannot open track` / loaded=False）。
>   详见 [3.11-MSX-X68000-NeoGeo-GG-SMS-NGPC.md](handover/3.11-MSX-X68000-NeoGeo-GG-SMS-NGPC.md) 与
>   [3.12-WiiU-PS3-X360-PSV.md](handover/3.12-WiiU-PS3-X360-PSV.md)。
> - **DC 接入**（2026-11-29 第七十七轮）：Flycast 核心安装、`RetroPlatform.Dreamcast`、
>   `.gdi/.cdi/.lst/.dat` + IP.BIN `SEGA SEGAKATANA` + SH4 ELF 识别、`SEGA_DREAMCAST` 存储、
>   按键（A/B/X/Y + L/R 扳机 + 摇杆 + 2P）、无 BIOS 自动 `reicast_hle_bios=enabled`。
>   本机没有 DC 游戏/BIOS：假 `.gdi` 实测 `Cannot open track` + `loaded=False`（优雅失败，不崩）。
> - **PS1 2048 数据镜像修复**（第四十二轮）：`.iso` / MODE1/2048 cue 被 PS1 防拷校验拒绝（BIOS 进 CD PLAYER）；
>   载入时自动展开成 2352 Mode2 缓存 `saves\Cache\PS1\…`，Beetle PSX 不认合成 2352 时本次自动用 PCSX-ReARMed；
>   Beetle PSX 按 SYSTEM.CNF 产品号选区域 BIOS；PCSX 记忆卡选项值修正为 `libretro`。
>   Silent Hill 与 SOTN 都已实测进入游戏，见 [3.7-PS §8](handover/3.7-PS.md)。
> - **Silent Hill 片头无音乐**（第四十三轮）：`TestRoms` 的 Silent Hill ISO 是 2048 提取（丢 Mode2 Form2 的 STR/XA 数据），
>   音乐无法从该镜像恢复；要音乐需原始 2352 镜像重新转换。见 [3.7-PS §8.1](handover/3.7-PS.md)。
> - **镜像转换支持 MDX 全轨**（第四十一轮）：MDX→CUE/BIN 拆成“数据轨 2048/扇区 + CD 音轨 2352/扇区 + PREGAP”，
>   实测土星月下数据 419,457,024 B + 警告轨 2,516,640 B，转出的 cue 能启动到标题；ISO 仍只留数据轨。
>   PS1/PCE 的“缺音轨”也一并复核：没 CDDA ≠ 没 BGM（PS1 Silent Hill 官方只有 1 条数据轨、SOTN 只有警告轨；
>   PCE 血之轮回 19 条 AUDIO 轨都在），详见 [2-扩展功能 §6](handover/2-扩展功能.md)、[3.7-PS](handover/3.7-PS.md)、[3.6-PCE §4.1](handover/3.6-PCE.md)。
> - **大窗口渲染卡顿修复**（2026-11-29 第三十九轮）：根因是 `OnPaint` 一直占着 `FrameLock` 做 GDI+ 双线性缩放，
>   2287×1769 实测 **108ms/帧**，把核心 `Run()` 一起堵死 → 核心 25fps、音频欠载 5.2 万/秒；
>   改为锁内 memcpy 快照 + `StretchDIBits`（>160 万像素用 COLORONCOLOR，小窗口 HALFTONE）：
>   同一窗口 **fps 59.8 / paint 59.8 / maxFrame≈3ms / 音频欠载 0**。新增 `RETROTOOL_PERF_LOG=1` → `notes\perf.log`。
>
> **本次同步摘要（第七十三轮）**：
> - 启动默认模式改为 `RetroPlatform.None`，无 ROM 时标题为 `RetroTool（默认模式）`，不加载 GBA 核心。
> - 专业核心选项窗口重做：搜索、分类分组、中文括号说明、备选项中文值、下拉宽度自适应、DPI 自适应。
> - 设置页全页自适应：按实际窗口/工作区/Dpi 调整导航、标签页、按钮；窄窗口滚动兜底；100%/300% 审计无控件重叠。
> - “简易预设”从倒带组移到“专业核心选项…”按钮下方。
> - 倒带：点按 1 步、按住 5→120 帧/秒加速、松开进入暂停；暂停内倒带键/逐帧键前后步进，任意键注入后恢复，ESC 取消回起点；倒带静音并清空音频队列；重机种按快照间隔（NDS 30、PS/SS/3DS/PSP 60）为最小步长。
> - 诊断/审计工具统一补 `[STAThread]`，不再弹拖放 STA 错误。
> - 回归：`RewindBehaviorTest`（点按/暂停步进/按键注入/ESC）、`SsAcceptance.ps1`、`SettingsShot`（100%/300%）、`KeySettingsTest` 均通过。
>> 新会话先读本文件顶部摘要 → 第二十三～七十三轮 → `handover\0-项目总目标.md` → 对应层；
> 构建用根目录 `build.ps1`（本机 execution policy 禁止脚本时用 `powershell -ExecutionPolicy Bypass -File`），
> 回归清单见 `1-前端与框架.md` 第 8 节。

- **2026-11-29 第七十三轮：交接档整理并同步 GitHub**
  - 把本轮默认模式、专业选项、设置自适应、简易预设、倒带暂停/步进/静音、诊断工具 STA 修复写入本交接档。
  - 将当前 `src/`、`handover/`、`tools/` 源码、根目录文档同步到 `C:\Users\wxj85\Desktop\TT-Emulator-Repo` 后提交推送。
  - 已同步到 `TT-Emulator-Repo` master 提交 `e0537d2`；exe 构建号见文档顶部。
## 开发环境：Git 代理（2026-11-28 配置）

- 配置位置：`C:\Users\wxj85\.gitconfig`（Git **global**，不是本仓库配置）
- 内容：

```text
[http]
    proxy = http://127.0.0.1:33210
[https]
    proxy = http://127.0.0.1:33210
```

- 原因：Clash/Tidalab 只开了 Windows 系统代理（`127.0.0.1:33210`），Git for Windows 使用 libcurl，**不读 WinINET 系统代理**；不显式配置时 Git 直连，小请求可通、大 pack 容易超时/Connection reset。
- 生效范围：**当前 Windows 用户 `wxj85` 的所有 Git 会话**（包括以后新的 DSH 会话/终端/IDE），不是全系统、不影响其他 Windows 用户；不是仓库级配置。
- 依赖：Clash 必须运行且 HTTP 代理端口仍是 **33210**。端口变了要重新设置；如果以后开 TUN/全局路由，建议撤掉代理避免双重代理。
- 本机验证：

```powershell
git config --global --get http.proxy
git config --global --get https.proxy
cd C:\Users\wxj85\Desktop\TT-Emulator-Repo
git ls-remote origin
```

- 撤销：

```powershell
git config --global --unset http.proxy
git config --global --unset https.proxy
```

- 2026-11-28 验证：`git fetch` 成功（拉到 `ttver1-20261128`、`v0.1-test` 标签），`git push` 返回 `Everything up-to-date`，本地/远端均为 `5c6a655`。

## GitHub 仓库约定（2026-11-28 建立，2026-11-29 补记）

- 仓库：`https://github.com/TT-Emulator/TT-Emulator`（公开，默认 `master`）；**发布副本** `C:\Users\wxj85\Desktop\TT-Emulator-Repo`。
  工作目录 `RetroTool` 本身不是 git 仓库 —— 改完要拷进副本再提交（`.gitignore` 排掉 `cores/ system/ saves/ config/ notes/`
  `*.exe *.dll` 和 `TestRoms/*`，只留 `TestRoms/README.md` 与 `manifest.tsv`）。
- **反馈入口已就位，同步 README 时不要删「## 反馈与测试」这一节**：
  - `README.md` 的「## 反馈与测试」段写明有效反馈必需的 5 项（版本/机种+核心/游戏名/现象+复现/日志行）；
  - `.github/ISSUE_TEMPLATE/bug_report.yml`：Bug 表单（版本、机种下拉、核心、游戏、现象+复现、日志、系统环境），
    开头写明**不要上传 ROM/BIOS/存档/3DS sysdata**；
  - `.github/ISSUE_TEMPLATE/config.yml`：把非 bug 引导到 Discussions 和 README「当前限制」；
  - 仓库已开 Discussions（默认 6 个分类：Announcements/General/Ideas/Polls/Q&A/Show and tell）；
  - 两个 Release（`v0.1-test`、`ttver1-20261128`）正文末尾各有「## 反馈」块（PATCH 正文不影响资产下载计数）。
- 建立提交 `8407517`（2026-11-28 23:5x，只加不删）；截至 2026-11-29 00:1x 远端 `master` = `4a18f72`。
- **判读坑**：GraphQL 的 `repository.issueTemplates` **只列 `.md` 模板**，YAML 表单在这里返回空数组是正常的
  （`flutter/flutter`、`home-assistant/core` 同样为空），不要据此认为模板无效；验证要用 REST 取文件 + 按 Issue Forms 规则检查。
- **看下载/访客数据**：Release 资产的 `download_count` 公开可查；clone/view 只有 owner 能查 `/traffic/*`
  （窗口仅 14 天，clone 计数**含 `git fetch`**、按 IP 去重 —— 走 Clash 代理时自己的操作也会抬高“唯一数”，
  不能当外部用户数）。本机 token 存在 Windows 凭据管理器（`cmdkey /list` 里 `git:https://github.com`，用户 `TT-Emulator`），
  可用 `git credential fill` 取 `gho_…` 调 API；`gh` CLI **未安装**、`%APPDATA%\GitHub CLI\hosts.yml` 无 token。

## 真游戏测试 ROM 库（2026-11-28 建立）

- 路径：项目根目录 **`TestRoms\`**；按平台分子目录：`FC\ SFC\ MD\ NDS\ 3DS\ PSP\ PSP\Homebrew\ GBA\`。
- 当前已收录：山脊赛车 2 / 战神斯巴达之魂 / 恶魔城 XX / 魂斗罗 / 坦克大战 / MD 街头霸王 2 / 炸弹人 /
  NDS 苍月 / 3DS 马车 7 / PSP homebrew（HelloWorld、cube、controller、savedata）/
  GBA 马里奥赛车 Advance、超级街霸 II Turbo Revival /
  GB Wario Land 1、Super Mario Land 1 / GBC Wario Land 3、Super Mario Land 2、塞尔达 大地之章/时空之章 /
  PCE Bomberman '93、PC Genjin、Gradius / PCE CD 血之轮回（`TestRoms\PCE-CD\CastlevaniaX-RondoOfBlood.cue`，已启动到开场）/
  PS1 月下夜想曲汉化版（`TestRoms\PS\Castlevania-SOTN-CHS.cue`，已到标题）/
  PS1 寂静岭日版（`TestRoms\PS\SilentHill-JP.iso`，SLPM_861.92，已到标题/开场）。
- `TestRoms\manifest.tsv`：文件、大小、SHA-256、原始路径、用途、备注；`TestRoms\README.md` 说明目录规则。
- **商业 ROM/ISO 不入 Git**：`.gitignore` 排除 `TestRoms/*`，只保留 README 与 manifest；
  新 ROM 按平台丢进去后，运行 `tools\UpdateTestRomManifest.ps1` 重新生成清单。
- 以后真游戏验收优先从 `TestRoms\` 调用；不要再依赖桌面/`D:\nds游戏` 的临时路径。

> **本轮（2026-11-27 凌晨，已完成）**：NDS 的“屏幕呈现 → 自由布局”改成**双窗口**（上屏主窗口 + 下屏独立窗口，
> 可放第二块/触摸屏），并把同一套逻辑**应用到 3DS**；修掉标题栏遮挡、上屏黑边、下屏边框细一圈、水平偏移、
> 两窗口同时绘制同一 Bitmap 崩溃等真 bug；补了**下屏焦点时按键转发**与**两个窗口算同一程序的失焦策略**。
> 3DS 用 Citra 已安装的 NCCH（.app→.cxi）**真机验收**：400×480、双窗口比例按真机（下屏 4:3 比上屏窄、居中）、
> 60fps、触摸正确；**红蓝 3D（anaglyph）实测可用**，频闪眼镜不支持。
> 详见 [双屏与3DS-20261127-handoff.md](handover/双屏与3DS-20261127-handoff.md)。
>
> **下一步：PSP（PPSSPP libretro）**，计划与验收清单见同一份交接文档 §5。
>
> **上一轮（深夜）**：用户真机试苍月报了三件事 —— ① 游戏内存档下次没了；② 存了即时存档、插上晓月再读档会崩；
> ③ 想要“载入 NDS 时可选插不插 GBA 卡”。
> 结论：①的根因是**前端把中文存档路径按 GBK 传给 melonDS，核心 fopen 静默失败**（GBA/GB 是前端自己写盘所以没事），
> 已改成 UTF-8，中文目录实测能写出 8192 B 的 `.sav`；②是 melonDS 状态里带卡带配置，现已记录每张即时存档的
> Slot-2 配置、不一致就拒绝读档（不做进程内重建核心，实测 melonDS 会 0x80000003 死进程）；③已做成载入时询问框。
> ④ 用户又反馈“NDS 玩起来像实机的 95%”，实测是**前端排帧丢了 21% 画面 + 每秒 ~8 次 31ms 帧间隔**（核心一直 59.8 fps），
> 已改成每帧回调重绘 + 高精度可等待定时器排帧，重绘 59.8 帧/秒、最长帧间隔 17.3ms。
> 详见 [NDS存档与Slot2-20261126-handoff.md](handover/NDS存档与Slot2-20261126-handoff.md)、
> [NDS排帧卡顿-20261126-handoff.md](handover/NDS排帧卡顿-20261126-handoff.md)。
> ⑤ 排帧修完用户又听到 GBA 开机动画/苍月片头“轻度毛爆”：查到的**可测回归**是启动音频欠载 40→80ms
> （补零=断口），已把开机预填盖住整条 waveOut 缓冲链（GBA 964→0），并把 melonDS 音频插值改成 Cubic / 16-bit；
> 但新旧构建的 loopback 录音毛刺指标完全一致，**用户听到的“片头毛爆”还没客观复现**，需要按
> [NDS音频毛爆-20261126-handoff.md](handover/NDS音频毛爆-20261126-handoff.md) §4 抓一次 clicks/日志。


## 2026-11-28 PSP 雏形（最新，先读这一节）

> **结论：PSP（PPSSPP libretro）已在 RetroTool 真实主窗口跑通**——homebrew `.pbp/.iso` 和真实商业游戏
> **《山脊赛车 2》**（`psy-ridr2.iso`，1.42 GB）都出画面、有声音、真机 `480×272`；
> 真实游戏**比赛段** 15 秒实测 `avg_fps=59.9 / avg_paint=60.0`、`maxGap≈17.6ms`、0 长帧。
>
> - 核心：`cores\ppsspp_libretro.dll` = **15,935,488 B**，SHA-256 `E5C30EF6…`（libretro buildbot nightly 2026-11-27）；
> - 资源：`system\PPSSPP\`（PPSSPP 1.20.4 便携版 assets，189 文件 / 21.4 MB），缺了会报 `Core system files missing`；
> - 验收素材：`C:\dev\_psp\roms\` 的 `HelloWorldPSP.pbp`（77,924 B）、`cube.iso`（468,992 B），来自
>   [pspautotests](https://github.com/hrydgard/pspautotests) 的 demos（开源 homebrew）；
> - 证据：`smoke-shot.png`（主窗口 HelloWorld 画面）、`_scratch\psp-hello.png`、`_scratch\psp-cube.png`；
>   `smoke-info.txt` 里 `platform=PSP`、`av=480x272`、`audio_open=True`、`clicks=0`；
>   `PspSpeedTest` 10 秒 `avg_emu=59.2 / avg_paint=59.3 / core_fps=59.940`；
>   输入：`controller.pbp` 在真实主窗口按住 `T`（摇杆上）→ `Analog Y 128→03`，截图 `_scratch\psp-input-*.png`；
>   `.iso` 也走真实主窗口验过（cube.iso，`av=480x272`）；
> - **2026-11-28 第二轮**：PSP 设置页（分辨率 1x/2x/3x、CPU 核心、自动跳帧）`PspSettingsTest` **16/16（现 24/24）**，
>   2x 实测 `av=960x544`；即时存档 `PspStateTest` **PASS**（`.rhs` 83,894,469 B，跨进程重开再读也 PASS）；
>   按键映射 `PspInputTest` **12/12 PASS**（A○/B×/X△/Y□/L/R/Start/Select/十字）；
>   **存档** `PspSavedataTest` **9/9 PASS**（savedata.elf 按 × 保存出 `PSP\SAVEDATA\...\DATA.BIN`，关核心重开按 ○ 读档）；
>   手柄映射 `GamepadTest` **17/17**（PSP 原生 ANALOG 分支；本机无手柄硬件）；README 已补 PSP 条目；
>   为此修掉两个连带问题：**状态操作必须在渲染线程执行**（UI 线程直接 serialize → 0xC0000005）、
>   槽位上限 64 MB→256 MB（PPSSPP 80 MB 才能读回）+ 大状态不存 undo（.rhs 从 160 MB 降到 80 MB）；
> - **2026-11-28 第四轮：真实游戏验收（用户提供山脊赛车 2）**：
>   `psy-ridr2.iso`（1,523,023,872 B）加载 → SELECT/START/○ 进比赛；真实 MainForm 比赛段 15 秒
>   **`avg_fps=59.9 / avg_paint=60.0`、`maxGap≈17.6ms`、0 长帧**；
>   截图 `_scratch\rr2-race-ui2.png`（POSITION 12/12、速度表、赛道）、`_scratch\rr2-menu2.png`；
>   一键验收 `tools\PspAcceptance.ps1` → **20/20 PASS**（含山脊赛车 2 与战神），报告 `_scratch\psp-acceptance-last.txt`；
> - **2026-11-28 第五轮（等《战神：斯巴达之魂》下载时的准备）**：
>   设置 → PSP 新增 **Fast Memory 兼容开关**（`pspfastmem=On/Off`，默认开；战神在该项开启时会崩溃，需关掉并重载）；
>   `PspSettingsTest` 升到 **24/24 PASS**；新增 `tools\bin\PspSoakTest.exe`（`--secs`/`--keys`/`--qte`/`--shot-dir` 逐秒 fps/长帧/截图）；
>   记录战神已知问题：Fast Memory 崩溃、QTE 后阴影黑块（PPSSPP #19501）、D3D11 渲染器黑方块（#20110，我们用 OpenGL）、
>   逻辑 30fps/输出 60Hz、核心带 ffmpeg+atrac3（过场解码可用）。拿到 ISO 后先关 Fast Memory 跑 `PspSoakTest`。
> - **2026-11-28 第六轮：战神：斯巴达之魂实机验收（`nrp-gowgosa.iso`，1,709,441,024 B）**：
>   **Fast Memory 关 + 30fps 补帧到 60**（`pspdup=On`）后，启动 → Santa Monica logo → 标题 → New Game →
>   海船开场 → 战斗/QTE；4 分半 `avg_fps=59.9 / avg_paint=58.8`，全局只有启动阶段 1 次 >40ms，
>   音频 `clicks=16 dropped=0`。**不开补帧时一进游戏就 30fps / 60ms 长帧**（前端按 60Hz 排帧），
>   已把“30fps 补帧到 60”做成 PSP 设置默认开；QTE 用 `PspSoakTest --qte` 自动交替 L/R 后提示消失。
>   证据 `_scratch\gow-title.png`、`gow-gameplay.png`、`gow-qte.png`；还没到存档点（SAVEDATA 目录已建但空）。
> - **2026-11-28 第七轮修复**：NDS 苍月 H 键失效——`config\keys-nds.txt` 里 `y=H` 同时残留 `stickright=H`，
>   `HandleStickKey` 在按键映射前把 H 吃掉；现在只有原生摇杆机种（3DS/PSP）才处理摇杆/6 轴键，
>   H 正常触发 Y（`KeyFixTest` PASS）。PSP 按键设置改成真机标签 **○×△□**（不再显示 ABXY）。
> - **2026-11-28 第八轮修复：NDS 单窗口左右黑边**——根因是 `CurrentAspect()` 写死 `32/51`（转轴间隙 24 时代），
>   后来真机间隙改成 88，窗口比画面宽，`Fit` 就左右留黑边。现按实际画面算：
>   NDS `256/(384+间隙)`、3DS 单窗口 `400/(480+56)`；截图 `_scratch\nds-bars-fix2\t006.png`（苍月满宽）、
>   `_scratch\3ds-bars-fix\t006.png`（马车 7 上屏满宽、下屏按 4:3 居中）。
> - **2026-11-28 第九轮：3DS 下屏边界**——单窗口下屏两侧原为纯黑，和黑色画面混在一起；
>   现在整块内容区先铺**转轴同色** (22,24,28)，下屏再描一圈 (60,64,72) 边，黑画面也能看出屏幕边界。
>   下屏按真机做**圆角 + 略厚边框**（圆角 ≈ 下屏宽 2.2%，边框 ≈ 宽/150，最小 2px；画面按圆角裁剪）。
>   截图 `_scratch\3ds-hinge\t006.png`、`_scratch\3ds-round\t006.png`；3DS 仍 59.3fps / 重绘 59.5。
> - **2026-11-28 第十轮修复：PSP 手柄映射不生效**——根因是 `MainForm._padMap` 在构造时固定成 GBA 映射，
>   `RefreshGameKeys()` 只刷新键盘、不刷新手柄；先开按键设置再载入 PSP 时，PSP 页设的映射被 GBA 映射覆盖。
>   现在 `RefreshGameKeys()` 同时刷新 `_keys` 与 `_padMap`；`PadMapTest` PASS（PSP 页 A(○)=B、B(×)=A、X(△)=Y、Y(□)=X）。
> - **2026-11-28 第十一轮：手柄不再受窗口焦点限制**（用户要求：手柄输入不侵占系统输入）：
>   `PollGamepad` 单机时窗口失焦也继续轮询/保持按键，不再 `ReleasePadButtons`；键盘仍只在前台窗口有效。
>   **例外**：NDS 本机双实例联机（`_ndsLinkRole != 0`）仍要求前台，避免两个实例同时吃同一个手柄。
>   注意：总设置里“失焦自动暂停”若开启，手柄虽收到但游戏是暂停的；当前 `inactive=None`（不暂停）。
> - **2026-11-28 第十二轮：摇杆检测 + 左右灵敏度**（3DS/PSP 按键设置页）：
>   实时显示左/右摇杆 X/Y 与 **L3/R3（摇杆按下）**；左右各一条 **50%~200% 灵敏度**滑动条，
>   存进 `gamepad-<机种>.txt` 的 `sensleft/sensright`，`MainForm.PollGamepad` 对模拟量按左右分别缩放并 clamp。
>   截图 `_scratch\psp-stick-detect.png`；`StickDetectTest` PASS（含连接状态、L3/R3、灵敏度保存读回）。
> - **2026-11-28 第十三轮修复：PSP 手柄“全按键无效、摇杆偶尔有效”**（战神实测）：
>   根因有三层——① `BuildInputMask` 只统计键盘，`RunOneFrame` 每帧 `ApplyMask` 会把手柄刚写进核心的按钮位清掉；
>   ② PSP/3DS 走原生摇杆分支，物理 D-pad 的 4~7 从未设置；③ XInput 轮询在 UI Timer，和核心渲染线程抢写。
>   修法：`BuildInputMask` 同时算 `_padButtons`；正常游玩不再每帧 `ApplyMask`（仅单帧模式保留）；
>   D-pad 4~7 无条件映射；`PollGamepad` 挪进 `RunLoop`（渲染线程）、`_windowActive` 缓存，单机不受焦点限制。
>   验收：用户战神实测手柄全部按键/摇杆正常；`PadMaskTest`/`PadMapTest` PASS；诊断日志存档 `_scratch\pad-diag-20261128\pad.log`。
> - **2026-11-28 第十四轮：新增 FC / SFC / MD（原生 1P/2P）**：
>   FCEUmm / Snes9x / Genesis Plus GX；`LibretroCore` 增加 port1 按钮，`PollGamepad2` 读 XInput #2；
>   按键设置机种页右下角“玩家 1P/2P”，FC 2P **无 Select**、MD 3 键只有 A/B/C/Start、SFC 2P 与 1P 同布局；
>   存档目录 `saves\Native\FC|SFC|MD\<游戏>\`。验收：2P 核心 port1 测试 PASS、按键 UI PASS、
>   FC/MD/SFC 均 60fps、FC 即时存档 PASS；截图 `_scratch\classic-*\t008.png`、`_scratch\twoplayer-keys2.png`。
>   详细：[3.5-FC-SFC-MD.md](handover/3.5-FC-SFC-MD.md)。
> - **2026-11-28 第十五轮：FDS + MD 6 键 + Mesen 崩溃修复**：
>   FC 设置页加 FDS BIOS 安装（`system\disksys.rom`，`mesen_fdsautoinsertdisk=On`）、菜单 F9 换面；
>   MD 按键页改成 6 键 A/B/C/X/Y/Z/Mode（X=10/Y=9/Z=11/Mode=2，键盘默认 V/B/N/M）；
>   Mesen 崩溃根因是 `Init()` 在 `retro_init()` 前设 video/audio/input 回调，已改为 env→init→回调，
>   Contra/Battle City 均 `exit=0`。FDS 缺 BIOS/样本，未做真实磁碟机验收。
> - **2026-11-28 第十六轮：PCE / PCE CD 接入**：
>   Beetle PCE（`mednafen_pce_libretro.dll`）；HuCard `.pce/.sgx`、CD `.cue/.ccd`（共用一个 PCE 页/按键页）；
>   CD BIOS `system\syscard3.pce` 安装入口；原生 1P/2P（I/II/Run/Select，port1）；
>   HuCard 实测：Bomberman '93 / PC Genjin / Gradius，`platform=PCE av=256x243`、59.8fps、2P PASS。
>   PCE CD 已用 `system\syscard3.pce` 启动血之轮回：BIOS 画面→Run→Konami→开场旁白，59.8fps；
>   仅到开场，未进关卡/存档/2P CD；`.chd` 仍归 PSP。详见 [3.6-PCE.md](handover/3.6-PCE.md)。
> - **2026-11-28 第十七轮：光盘镜像转换**（文件 → ROM 操作 → 光盘镜像转换…）：
>   支持 MDX/ISO/CUE+BIN/CCD/CHD 源，输出 ISO / CUE+BIN / CHD（CHD 需 `chdman.exe`）；
>   MDX 是 Daemon Tools 容器，本机这份是 **Saturn**《月下夜想曲》，不是 PS1；
>   MDX 实测剥离 64B 头 + ISO PVD 截断，输出 421,955,584 B，SHA-256 与手工剥离版一致；
>   PS1 仍缺一份真正的 PS1 镜像（Beetle PSX 核心/BIOS 已准备）。
> - **2026-11-28 第十八轮：PS1 接入（第一版，已修性能）**：
>   平台判定 `.cue/.ccd/.img/.iso` 按数据轨 `PLAYSTATION` 标识识别；PCSX-ReARMed 主核心，
>   Beetle PSX / HW / SwanStation 均作为可接核心；
>   `scph5500/5501/5502` BIOS / 设置页 / 1P-2P（○×△□/L1/R1）已接；
>   `TestRoms\PS\Castlevania-SOTN-CHS.cue` 已过 BIOS→SCEI→中文标题，2P 输入 PASS；
>   **根因是 PS1 每 12 帧做一次倒带快照（~100ms），不是核心慢**；PS1 关闭倒带后
>   PCSX/Beetle/HW/Swan 四核心均 **59.8~60.0fps、0 长帧**。Swan 必须强制软件渲染，
>   否则 D3D11 初始化失败会黑屏。详见 [3.7-PS.md](handover/3.7-PS.md)。
> - **2026-11-28 第十九轮：PS1 画面与 Silent Hill**：
>   PS1 独用 Bilinear（其他机种最近邻），减少 320×240 放大毛刺；黑横线确认是 BIOS 启动动画，
>   不是前端扫描线。`F:\NewImage.mdx` 是日版 **Silent Hill SLPM_861.92** 数据 ISO；
>   已收进 `TestRoms\PS\SilentHill-JP.iso`，PCSX 到标题/开场，60fps。
>   已知 RHP 防盗版、PAL LibCrypt、Beetle PGXP/widescreen 过场冻结、MDX 无 CD 音轨；
>   应对见 [3.7-PS.md §7](handover/3.7-PS.md)。
> - **2026-11-28 第二十轮：核心选择 + PS 记忆卡**：
>   每个机种页底部增加核心下拉（扫描 `cores\`，未调试核心标“暂不支持”）；
>   选择写入 `settings.txt` 的 `core.<机种>=...`，`ResolveCorePath` 优先用它；左侧栏“添加核心”已移除。
>   PS 页增加 128KB 记忆卡管理（新建/导入/清空），默认 `saves\MemoryCards\PS\ps-card1.mcd`；
>   Beetle/Swan 直接读写，PCSX 在每游戏 `.sav` 与这张卡之间启动前/关闭后同步（实测 SHA 一致）。
- **2026-11-28 第二十一轮：项目目录整理**：
  测试工具全部移到 `tools\bin\`（`tools\bin` 内用 junction 指回 `cores`/`system`/`saves`/`config`/`assets`/`TestRoms`/`notes`，保证 BaseDirectory 仍能工作）；
  根目录截图移到 `screenshots\legacy\`，原 `_scratch` 移到 `screenshots\_scratch` 并在根目录留 junction；
  图标移到 `assets\icons\`（`app.ico` + 机种图的目录），提示音移到 `assets\sounds\`，报告移到 `notes\reports\`；
  旧 `RetroTool`/崩溃副本 74 个按 `历史版本\v0.8-日期-时间` 归档，每个目录有 `版本信息.txt`；
  清单 `notes\organize-history-20261128.tsv`、`notes\organize-moved-files-20261128.tsv`；
  测试工具现在用 `.\tools\bin\PspSoakTest.exe` 这类路径，根目录只保留 `RetroTool.exe`、构建文件、文档和资产目录。
- **2026-11-28 第二十二轮：PS1 L2/R2 + 双摇杆**：
  PS1 动作新增 L2/R2/L3/R3；libretro 位 12/13/14/15；键盘默认 Q/E、`[`/`]`，手柄 LT/RT、L3/R3；
  左右双摇杆走 libretro ANALOG index 0/1，1P/2P 的 port0/port1 都支持；键盘右摇杆默认小键盘 8/5/4/6。
  键位页 PS 页现有 24 个键盘项、16 个手柄项；`PsControllerTest` 全项 PASS，截图 `screenshots\ps-controller-keys.png`。
- **2026-11-28 第二十三轮：PS1 震动 / 双摇杆键位 / 1P-2P 手柄分配 / 倒带**：
  - 手柄震动：`LibretroCore` 接 `SET_RUMBLE_INTERFACE`，XInput `SetVibration` 映射 1P/2P 所选手柄；
    PCSX 选项 `pcsx_rearmed_vibration`，系统设置“手柄震动”开关；无实物手柄时用回调测试。
  - 2P 键盘摇杆：1P/2P 各一套 Stick/Stick2 状态；2P 默认键位避开 1P；
    键位设置里 1P/2P 切换后可分别设置，和另一玩家键位冲突会弹确认框。
  - 手柄分配：系统设置总页新增 1P/2P 手柄下拉（XInput 0~3，显示已连接/未连接），可刷新；
    1P/2P 不能选同一只；选择写 `pad1`/`pad2`，`PollGamepad` 用所选编号。
  - PS1 倒带：恢复倒带，60 帧（1 秒）一个检查点、60 个检查点=60 秒窗口；
    原始序列化约 2ms 留在渲染线程，Deflate 约 37ms 交给后台线程，30 秒实测 60fps/0 长帧；
    `PsRewindTest` 3 秒产生 3 个快照并成功回退。
  - 全局倒带窗口：其他机种仍是 300 检查点 × 12 帧 = 60 秒；PS1 也是 60 秒。

- **2026-11-28 第二十四轮：NDS 竖屏（双方向）与即时画面切换**：
  - NDS 设置新增“竖屏方向”：关闭 / 顺时针 90° / 逆时针 90°；工具菜单也可直接切换；
  - 竖屏下三种呈现方式都保留：分离式（左右排列 + 竖向转轴）、贴合（左右无缝）、自由布局（上/下屏独立窗口各按 192×256）；
  - 每块屏单独旋转 90°，上屏在左、下屏在右；CW/CCW 触摸逆变换不同；
  - 画面呈现/间距/竖屏方向改为即时应用，不再弹“重载 ROM”；仍需要重载的只剩 NDS 控制台模式、开机直启、Slot-2 GBA；
  - 截图：`screenshots\nds-portrait-split-cw.png`、`nds-portrait-split-ccw.png`、
    `nds-portrait-combined-cw.png`、`nds-portrait-free-top.png`、`nds-portrait-free-bottom.png`。

- **2026-11-28 第二十五轮：系统设置打开慢（5 秒）修复**：
  - 根因：`SystemSettingsForm.BuildPlatformTabs` 每个机种页都调 `CoreRegistry.ScanCores`，
    每次重新枚举 `cores\*.dll`，并对每个 DLL 做 `PeekSystemInfo + Identify`（后者又 LoadLibrary 一次）；
    本机 11 个机种页 × 约 420ms = 4.2 秒，构造函数实测 4.4 秒；
  - 处理：`CoreRegistry` 增加按 DLL 路径/大小/时间戳失效的 `retro_get_system_info` 缓存，
    并新增 `ScanAllCores` 一次扫描所有 DLL、按机种分组；`ScanCores` 只读缓存；
    `CoreSummary`/`Identify` 也复用同一缓存；
  - 实测：冷启动构造函数 4427ms → **309ms**；11 个机种扫描合计 4231ms → **244ms**；
    设置窗口 Show 约 82–90ms；`SettingsTabsTest` 67/67 PASS；
  - 工具：`tools\SettingsTimingTest.exe` 可复测 `ctor_ms/show_ms`，加参数 `scan` 可看逐机种扫描耗时。

- **2026-11-28 第二十六轮：NDS 横竖屏切换保持尺寸/位置**：
  - 切换竖屏/呈现方式不再调 `ApplyDefaultWindowSize`（会跳到默认大窗口），改为 `ReflowNdsWindowAfterLayout`：
    按旧窗口“每块屏幕的像素缩放”计算新布局的目标客户区，保持旧窗口中心；
  - 目标外框按当前显示器工作区缩放/夹紧，窗口不会超出屏幕；
  - 双窗口/自由布局的下屏窗口也对齐后夹进工作区；
  - 实测 304×585 横屏分离式 → 554×325 竖屏分离式，面积基本一致；窗口移到屏幕右下角后再切回仍 `inside=True`；
    自由布局主/下屏均 `inside=True`；同核心继续跑 44 帧/0.7 秒；
  - 工具：`tools\NdsPortraitTest.exe <nds> <core>` 会打印 `old/new/inside/clamp_inside/free_*_inside`。

- **2026-11-28 第二十七轮：NDS 双窗口默认上下对齐、取消跟随**：
  - 双窗口默认位置改为：下屏外框顶 = 主窗口外框底 + 4px（旧实现用画面区底，标题栏会压住主窗口底边）；
  - `AutoFollowBottom` 在移动/缩放主窗口时只更新菜单状态，不再调用 `AlignAndFitBottom`；
  - 竖屏/布局切换仍显式重新对齐，但 `AlignBottomBelowMain` 只做水平夹紧，垂直方向交给 `AlignAndFitBottom` 缩小主窗口，
    避免“下屏被向上夹进主窗口造成互相遮挡”；
  - 实测：初始 `initial_stacked=True`、`follow_unchanged=True`；切竖屏后 `after_stacked=True`；
    主窗口 304×... 内、下屏也 `inside=True`；同核心继续跑 43 帧/0.7 秒。

- **2026-11-28 第二十八轮：NDS 双窗口竖屏左右平齐修正**：
  - 双窗口（自由布局）竖屏时主窗口在左、下屏窗口在右，上边同高、中间 4px，不再上下堆叠；
  - 不再为了塞下上下堆叠而缩小主窗口；只有整个左右组合超出工作区时才整体等比缩小；
  - 双窗口横屏默认仍是上下对齐（下屏外框顶 = 主窗口外框底 + 4px）；拖动主窗口不带动下屏；
  - `NdsPortraitTest`：初始 `initial_stacked=True`、`follow_unchanged=True`；
    竖屏后 `after_side_by_side=True`，主窗口约 320×417、下屏约 286×392，均在屏内；
  - 竖屏单窗口的分离式/贴合仍保持 §2.7.3 的左右双屏布局。

- **2026-11-28 第二十九轮：双窗口重启后仍左右排列的根因修复**：
  - 现象：手动启动、载入 NDS 后主窗口在左、下屏窗口在右；实测旧进程窗口
    `main={205,24,393×624}`、`bottom={675,232,404×326}`，并非初始上下对齐；
  - 根因：竖屏自动左右排列时程序把下屏位置写进 `settings.ndsbottom`，且 `_bottomAutoAligned` 被标记为 false；
    下次启动把它当“用户手动位置”恢复，所以一左一右；
  - 处理：新增并持久化 `settings.ndsbottomauto=On/Off`；自动对齐时保持 On，启动时 On 就忽略旧的
    `ndsbottom`，按上下默认位置重排；只有用户手动拖动/缩放下屏才写 Off 并恢复手动位置；
  - 自动左右/上下排列期间设置 `_bottomMovingProgrammatic`，避免自动移动被误判成手动；
  - 实测新版本正常启动：`main={438,8,385×330}`、`bottom={438,342,385×312}`；
    `initial_stacked=True`、`follow_unchanged=True`；竖屏 `after_side_by_side=True`。

- **2026-11-28 第三十轮：双窗口竖屏菜单栏高度补偿**：
  - 主窗口有 25px 菜单栏，下屏窗口没有；之前只对齐外框顶，导致游戏画面顶边差 25px；
  - `NdsBottomForm.TopInset`：竖屏左右平齐时给下屏顶部补与主菜单栏等高的留白，窗口外框顶和画面顶边同时对齐；
  - 实测 `main_screen_top=68`、`bottom_screen_top=68`；主窗口约 320×417、下屏约 286×421；
  - 横屏上下对齐、拖动主窗口不跟随、`ndsbottomauto` 忽略旧坐标的行为保持不变。

- **2026-11-28 第三十一轮：取消黑边、画面顶边对齐、横竖屏不记忆/呈现偏好记忆**：
  - 取消 `TopInset` 顶部黑条；双窗口竖屏改为窗口不要求顶边对齐，只把下屏窗口竖向偏移，
    使两边的**游戏画面顶边**同一水平线；
  - 竖屏左右组合整体在工作区居中，不再顶到屏幕上方；工作区不够时才整体缩放；
  - **横竖屏不记忆**：设置/菜单切换只影响本次运行，`SaveSettings` 固定写 `ndsportrait=Off`，启动默认横屏；
  - **画面呈现方式记忆**：新增 `_ndsViewPreference`，只有用户在设置里手动改“屏幕呈现”才更新；
  - **关闭下屏窗口**只临时变成单窗口无缝模式，不改变/不保存呈现偏好，下次启动仍恢复用户选的双窗口/分离/贴合；
  - 实测：`initial_stacked=True`、`follow_unchanged=True`；竖屏
    `after_main={335,127,320×417}`、`after_bottom={659,156,286×392}`，
    `main_screen_top=195`、`bottom_screen_top=195`、`inset=0`、`after_side_by_side=True`；
    把 `ndsportrait` 设为 CW 后启动仍 `loaded_portrait=False`。

- **2026-11-28 第三十二轮：双窗口竖屏画面顶边实际对齐**：
  - 上一版用“窗口外框 + 标题栏”估算画面顶边，但主/下屏的 Fit 缩放会在内容区里垂直居中，实际画面顶边仍有偏差；
  - 新增 `MainNdsPortraitScreenTopOffset` / `BottomNdsPortraitScreenTopOffset`，按主/下屏真实的
    `ScaleMode + 192×256 旋转源 + 客户区` 计算各自画面顶边偏移，再把下屏窗口定位到同一画面顶边；
  - 不加 `TopInset` 黑边；窗口顶边允许不同，画面顶边严格相同；
  - 实测：`main_screen_top=191`、`bottom_screen_top=191`、`inset=0`；
    主窗口 `{335,127,320×417}`、下屏 `{659,152,286×392}`，左右排列且整体居中；
  - `initial_stacked=True`、`follow_unchanged=True`；竖屏启动仍固定横屏，呈现偏好只在手动改设置时更新。

- **2026-11-28 第三十三轮：竖屏切回横屏时窗口被缩小/位置错乱修复**：
  - 复现（设置页路径）：竖屏 320×417 切回横屏后主窗口变成 320×240 外框、下屏 185×164，比例/位置都不对；
  - 根因：`AlignAndFitBottom` 只会在下屏超出工作区时循环**缩小主窗口**，最多 4~5 次后主窗口缩到 169×150 client；
    并且循环结束后没有按最终主窗口重新给下屏定尺寸，导致下屏沿用旧尺寸；
  - 处理：`AlignAndFitBottom` 改为先整体上移主窗口；只有顶到工作区上边仍放不下才缩小主窗口；
    循环结束后再次 `AlignBottomBelowMain` 按最终主窗口重新定下屏尺寸/位置；
  - 实测设置页切回横屏：`settings_off_main={309,33,373×330}`、`settings_off_bottom={309,367,373×305}`，上下对应正确；
  - 菜单路径、初始启动仍 `initial_stacked=True`；竖屏画面顶边 `main_screen_top=191`/`bottom_screen_top=191` 不变；
  - 移除调试日志；黑边仍为 0。

- **2026-11-28 第三十四轮：误点 NDS 联机后关闭 2P，双窗口变左右排列**：
  - 复现：NDS 联机会另起一个 RetroTool 进程；`TryArrangeWindows` 把两个主窗口自动分屏，
    1P 主窗口被移到左半屏 `{0,0,640×672}`，下屏窗口没有跟随，停在原位置，于是看起来一左一右；
  - 关闭 2P 后旧版只在 2 秒后把玩家槽位清掉，没有撤销自动分屏，主窗口继续留在左半屏；
  - 处理：新增 `_tiledByPeer` 标记；`ApplyTileLayout` 设置；`_playerWatch` 检测到没有其他主窗口时调用
    `RestoreAfterPeersGone()`，双窗口按默认上下位置重新对齐并保存 `ndsbottomauto=On`；
  - 实测双开 NDS：1P 被分屏到 `{0,0,640×672}`；关闭 2P 等待 2 秒后恢复
    `main={438,8,385×330}`、`bottom={438,342,385×312}`，配置 `ndsbottomauto=On`；
  - 不要求窗口被用户手动拖动；用户手动位置仍由 `ndsbottomauto=Off` 保护。

- **2026-11-29 第三十五轮：竖屏双窗口主屏左右黑边**：
  - 现象：主窗口 320×421、客户区 304×?，画面 192×256 按高度 Fit 后被居中，左右出现黑边；
  - 根因：主窗口 `MinimumSize.Width=320`，`FitMainNdsPortraitContentAspect` 想把客户区宽度压到 270 时被最小宽度拦回，
    内容区宽高比仍不是 0.75；
  - 处理：宽度不能再窄时改为**增加高度**，让内容区宽高比精确到 192:256；高度仍在工作区内；
  - 实测：主窗口 320×463、客户区 304×424（内容 296×395，比例 0.749），下屏 320×438；
    `main_screen_top=168`、`bottom_screen_top=168`，主屏左右黑边消失；无 TopInset 黑边；
  - 横屏默认上下对齐、竖屏不记忆、呈现偏好只手动设置记忆等行为不变。

- **2026-11-29 第三十六轮：3DS 竖屏模式**：
  - 查证：3DS 上屏 400×240（5:3）、下屏 320×240（4:3），原 3DS/New 3DS/XL 物理尺寸均不同；
    因此竖屏不强行等高，旋转后按真机比例**横中线对齐**；
  - 单窗口：上屏 240×400 在左、下屏 240×320 在右；双窗口：主窗口/下屏窗口左右排列；
  - 内容区按真实比例调整，避免 NDS 那类左右黑边；切回横屏优先上移，必要时才缩主窗口；
  - 3DS 横竖屏不记忆（默认横屏），3DS 双窗口偏好独立 `threeddual` 记忆；关闭下屏为临时单窗口；
  - 实测 Mario Kart 7：双窗口竖屏主 320×561、下屏 320×437；切回横屏主 439×317、下屏 356×292；
    单窗口竖屏 573×478，切回 434×617；均无崩溃；
  - `SettingsTabsTest` 仍 69/69 PASS。
  - 工具：`tools\ThreeDsPortraitTest.cs`，可复测 3DS 单/双窗口竖屏与切回横屏。
  - 设置 UI：3DS 页新增“竖屏方向”；双窗口复选框改为 `ResultThreeDsDualDirty`，只在手动改时写 `threeddual`。

- **2026-11-29 第三十七轮：根目录隐藏 GUID_RetroTool.exe 清理**：
  - 现象：根目录又出现 3 个隐藏的 `GUID_RetroTool.exe`，之前交接档写“根目录只保留 RetroTool.exe”但清理脚本/检查用了
    `Get-ChildItem` 未加 `-Force`，隐藏文件被漏掉；
  - 这三个是 Windows/杀软在替换运行中的 exe 时留下的隐藏临时副本（GUID 前缀，非 build.ps1 生成，源码里无 GUID 复制逻辑）；
  - 已归档：
    - `历史版本\v0.8-2026-11-28-231920`（B465）
    - `历史版本\v0.8-2026-11-28-232427`（087D）
    - `历史版本\v0.8-2026-11-28-234958`（044C）
    每个目录都有 `版本信息.txt`（大小/时间/SHA-256）；清单 `notes\organize-temp-exes-20261129.tsv`；
  - 现在根目录 exe 严格只有一个 `RetroTool.exe`（536,576 B @2026-11-29 00:16:41）；
  - **以后根目录清理/验收必须用 `Get-ChildItem -Force`，并检查 `Attributes` 含 Hidden 的文件；**
    历史版本 README 已补这条规则。

- **2026-11-29 第三十八轮：SS（世嘉土星）第一版**
  - 核心：libretro buildbot 的 `mednafen_saturn_libretro.dll`（Beetle Saturn v1.32.1，
    **8,072,333 B**，SHA-256 `8FFD5D7D…7873`）；纯软件渲染、`needs_fullpath=true`；
  - BIOS：用户提供 `D:\模拟器\SS_SSF\Bios`，复制为 `system\sega_101.bin`（`SEGA101[C]_V0.11.BIN`）和
    `system\mpr-17933.bin`（`V-Saturn 1.01 region free.bin`），各 524,288 B；md5 与 libretro 标准值不同但能启动日版；
  - 镜像：`E:\baidudownload\恶魔城月下夜想曲日版.mdx`（421,974,384 B）实测布局 =
    64 B 头 + 数据轨 204,813×2048 + 警告音轨 1,070×2352 + 656 B 尾（逐字节吻合）；
    按 2048/扇区展开成 `TestRoms\SS\Castlevania-SOTN-SS.iso`（**206,033 扇区 / 421,955,584 B**）+ `.cue`（MODE1/2048）；
    `.m3u`（单盘）也验过；
  - **音频纠错（2026-11-29 用户实测完整序章后）**：游戏 BGM/音效全在数据轨 `SD\*.PCM`
    （**62 个 / 310,489,484 B = 296.1 MB**，`DVI.` ADPCM），不依赖 CD 音轨；盘上唯一 CD 音轨是
    “勿放 CD 机”的警告（Alucard 日配，1,220 扇区 / 16.27 s，含 150 扇区 pregap），本 MDX 完整保留，
    已导出 `_scratch\ss-warning-track.wav`（14.27 s）。之前“没有 BGM”的说法作废；
  - 前端：`Platform.cs` 加 SS 与 `SEGA SEGASATURN` 识别（cue/ccd/img/iso/mdx/m3u）；`PlatformRegistry` SS 页；
    `CoreRegistry` SS 核心 + 两个 BIOS 槽；`MainForm` 核心解析/存档目录/BIOS 检查/system 目录/核心选项/
    4:3 画面/Bilinear/倒带 1 秒快照/MDX 转换流程（启动参数与“打开 ROM”两条路径）；
    `SystemSettingsForm` 的 SS 页（BIOS 状态+安装、区域、卡带）；`KeyBindingConfig` SS 14 键与 RetroPad 映射；
  - 按键：A/B/C/X/Y/Z → RetroPad 0/8/11/1/9/10，L/R=12/13，Start=3，Mode(Select)=2；1P/2P 都验；
  - 验收：`PspSoakTest` 50 秒 **avg_fps=59.8 / 0 长帧 / audio clicks=0**；
    截图 `_scratch\ss-soak1\t050.png`（标题）、`_scratch\ss-input3\t057.png`（GAME START）、
    `t066.png`（SELECT YOUR DESTINY 存档选择）；`TwoPlayerTest ss` 18 项 PASS；
    `SsStateTest` 存档/读档/倒带快照/32KB 后备内存 PASS；`SsSettingsTest` PASS；
    `KeySettingsTest` 31/31、`SettingsTabsTest` 74/74；
    一键 `tools\SsAcceptance.ps1` → **SS ACCEPTANCE: PASS**（18 项，`_scratch\ss-acceptance-last.txt`）；
  - 已知问题：开机到标题约 **45 秒**（转 2352、换 V-Saturn BIOS 后逐秒一致 → 与音轨无关，
    怀疑核心 CD 读速或游戏自身加载，未定论）；游戏内存档已由用户手动验证（**存档还在**）；
  - 工具：`tools\SsProbe.cs`（核心级逐秒 fps/截图/按键）、`SsStateTest.cs`、`SsSettingsTest.cs`、
    `Ss2352.cs`（2048→2352 实验转换）、`SsAcceptance.ps1`。

- **2026-11-29 第三十九轮：大窗口“画面和音乐都非常卡顿”根因修复**
  - 现象（用户手动打开 SS 月下）：真实窗口 2287×1769、`scale=Fit`，画面明显卡、音乐断续；
  - 先加通用逐秒日志（`RETROTOOL_PERF_LOG=1` → `notes\perf.log`），实测：
    `fps=25 / paint=12.5 / maxFrame=66ms / longPaints=13/s / audio underrun+52,000/s`；
  - 定位：`OnPaint` 在 `lock (_core.FrameLock)` 里用 **GDI+ Bilinear** 缩放整帧，2287×1769 实测
    **108ms/帧**（`tools\bin\ScaleBench.exe` 数据：GDI+ Bilinear 108ms、GDI+ Nearest 4ms、
    StretchDIBits COLORONCOLOR 1.6ms、HALFTONE 8.4ms）；慢画期间核心 `Run()` 拿不到 FrameLock，
    被拖到 25fps，音频缓冲随之饿死；
  - 处理：
    ① `LibretroCore.CopyFramePixels()`：只在锁内把 330×240×4 拷到调用方缓冲（≈0.3ms），绘制在锁外；
    ② `MainForm.BlitFramePixels()`：`StretchDIBits` 直接缩放（不再经 GDI+），
       >160 万像素用 COLORONCOLOR（最近邻，几毫秒）、小窗口 PS/SS 仍用 HALFTONE（平滑）；
    ③ NDS/3DS 分屏路径照旧走 GDI+，但改成在锁外的帧拷贝（`SnapshotFrame`）上画，不再堵核心；
    ④ 新增 `RETROTOOL_PERF_LOG=1` 逐秒日志（fps/paint/maxFrame/longPaints/欠载/快照数/内存/窗口），
       以后“卡不卡”直接看数字；
  - 实测（同一 2287×1769 窗口、SS 月下、连跑 89 秒）：
    `fps=59.8 / paint=59.8 / maxFrame 2.8~4.2ms / maxPaintGap≈18ms / longPaints=0 /
    audio underrun 0 clicks 0`（仅第 1 秒启动阶段 underrun+1222）；内存 ~289MB（60 个倒带快照）；
    日志存档 `notes\reports\ss-perf-20261129.log`；截图 `screenshots\ss-bigwindow.png`；
  - 回归：GBA（2572×1769）/3DS（1280×1769）/PS1（2287×1769）各跑 9 秒均 59.7~59.9fps、0 长帧、
    音频 0 欠载；NDS 画面正常（`_scratch\nds-regress\t010.png`）；`SsAcceptance.ps1` 仍 PASS；
  - 边界：大窗口下 PS/SS 由双线性改为最近邻（像素更锐利、边缘更硬），≤160 万像素窗口仍平滑；
    这是用“跟得上 60fps”换“4K 下的柔和边缘”，见 [3.8-SS.md §2.2](handover/3.8-SS.md)。

- **2026-11-29 第四十轮：SS 音频结论纠正（用户实机验证）**
  - 用户反馈：完整序章玩到第一个存档点，**BGM/音乐没有任何缺失**；游戏内存档成功（重开档还在）；
  - 复核盘面（redump T-9527G TOC）：**数据轨 204,813 扇区 + 警告音轨 1,220 扇区**
    （pregap 150，实际内容 1,070×2352 = 2,516,640 B ≈ 14.27 s），合计 206,033 扇区；
  - 游戏声音来源：数据轨 `SD\` 下 **62 个 `*.PCM`，310,489,484 B = 296.1 MB**（`SD01.PCM` 头 `DVI.`，ADPCM），
    **不读 CD 音轨** → 之前“没有 CD 音轨 = 没有 BGM”的判断作废；
  - MDX 实测布局：64 B 头 + 204,813×2048 数据 + 1,070×2352 音频 + 656 B 尾 = **421,974,384 B**
    （与文件大小完全一致）；警告轨是从 `419,457,088` 起的 14.27 s 16-bit stereo PCM，
    已导出 `_scratch\ss-warning-track.wav` 供试听；
  - 转换流程不变（`64 B 头 + 2048/扇区` 展开成 206,033×2048 的 ISO，末尾 2.5 MB 是音轨区被当数据扇区，
    游戏不读）；要“放进 CD 机播放警告轨”需要 CUE+BIN 保留音轨（未做，暂无需求）；
  - 键位：用户把 SS 键位改成 `a=H / b=J / c=K / x=Y / y=U / z=I / l=B / r=N / start=G / mode=F`
    （`config\keys-ss.txt` 06:37）；`TwoPlayerTest` 原来硬编码默认键 → 误报 FAIL，已改为按实际配置取键，
    `SsAcceptance.ps1` 重新 **PASS**；
  - “开机 45 秒”归因更新：转 2352 / 换 BIOS 都一样，且与音轨无关，仍怀疑核心 CD 读速或游戏加载，未定论。

- **2026-11-29 第四十一轮：镜像转换修成“MDX 全轨”版 + PS1/PCE 音轨复核**
  - **转换器（`DiscImageConverter`）**：
    - MDX v2 解析改为读 64 B 头的 `footer_offset`（0x30，数据区 = footer−64）与 `blockinfo_size`
      （0x38，footer 大小 = 值+448）；尾部 TOC 加密无法直接读，改用 PVD 反推数据/音轨分界：
      `D = (2352*V − 数据区字节 − 2352*150) / 304`（V 含音轨的土星盘）或 `V` 就是数据轨；
    - 数据轨支持 2048/扇区（ISO 式）与 2352/扇区（PS1 Mode1/2，按同步头判断）；
    - CUE/BIN 输出保留音轨：数据轨一个 bin、音频轨一个 bin（2352/扇区），CUE 写
      `TRACK 02 AUDIO` + `PREGAP 00:02:00`；ISO 输出只留数据轨并提示；
    - 修掉 cue 读写两个坑：写出的 cue 带 BOM 导致再解析时第一条 `FILE` 丢失；解析 `PREGAP` 行；
  - **实测**：Saturn 月下 MDX（421,974,384 B）→ `SOTN (Track 1).bin` **419,457,024 B（204,813 扇区）**
    + `SOTN (Track 2).bin` **2,516,640 B（1,070 扇区 / 14.27 s）**，与 redump TOC 一致；
    转出的 cue 用 `CoreTest` 加载、`SsProbe` 55 秒跑到标题（t050 与原来一致）；
    cue→cue 再转换后 PREGAP 与两轨大小保持不变；
  - **PS1 复核**：Silent Hill 官方盘（SLPM-86192）**只有 1 条数据轨**（psxdatacenter 的 Number Of Tracks=1），
    音乐/语音在 `SILENT.`/`HILL.` 数据文件里；SOTN PS1 cue 只有 1 条预警音轨（18,594 扇区 ≈ 4:08,
    即 Alucard 警告），BGM 走 XA → 之前“没 CDDA 就没 BGM”的结论同样作废，已在 3.7 改正；
  - **PCE CD 复核**：血之轮回 cue 共 22 轨（track 1 AUDIO 52 s、track 2 数据、tracks 3–21 AUDIO、
    track 22 数据）；标 AUDIO 的轨无同步头、标 MODE1 的两轨有同步头+mode1，cue 类型与镜像一致；
    抽测 tracks 3/4/10/20 的 PCM RMS ≈ 1662/1689/556/536（非静音）→ **CD-DA BGM 轨完整**；
    两条数据轨布局不常见，若以后选曲/音轨错位先怀疑 cue；
  - **“转 2352”说明**：`tools\Ss2352.exe` 只是诊断实验——把 2048 的 ISO **人工展开**成
    2352/扇区（12 B 同步 + MSF 头 + 2048 数据 + 288 B 零 ECC），生成 484,589,616 B 的 Mode1/2352 镜像，
    用来验证“45 秒开机是不是 2048/2352 格式导致”；结果逐秒画面和 45 秒完全一样 → 不是格式问题。
    它不是可用的盘（ECC 全 0、音轨区还当数据），也没进程序；没有报错是因为 mednafen 不校验 ECC，
    游戏读到的用户数据与 2048 镜像一致。
  - exe：`550,912 B`（第四十二轮后为 `555,008 B` / `E575DCA8…F1A9`）。

- **2026-11-29 第四十二轮：PS1 2048 数据镜像 BIOS 进 CD PLAYER 修复**
  - 现象：用户手动载入 `TestRoms\PS\SilentHill-JP.cue`，BIOS 直接进 **CD PLAYER**；
  - 核心日志（`RETROTOOL_CORE_LOG=1`）：PCSX `CheckCdrom: missing lic sector?` → `unsupported/invalid CD image`；
    镜像本身没问题（SYSTEM.CNF `BOOT = cdrom:\SLPM_861.92;1`、PS-X EXE、license sector 4 都在）；
  - 根因：PS1 防拷校验按 **2352/扇区 Mode2** 读盘；MDX 转出的 `.iso` 是 **2048/扇区**（cue=MODE1/2048），
    PCSX / Beetle PSX 都不接受这种 cue，BIOS 就把盘当音频 CD；
  - 修复：
    1. 新增 `src\Ps1IsoAdapter.cs`：载入 PS1 的 2048 数据镜像时自动展开成合成 Mode2/2352
       （sync+MSF+subheader+2048+零 EDC/ECC），缓存到 `saves\Cache\PS1\<游戏>\disc.bin` + `disc.cue`，
       `source.txt` 记录源路径/大小/时间戳，命中直接复用；多轨 cue 不动（避免丢音轨）；
    2. Beetle PSX 不认合成 2352（仍 CD PLAYER）：检测到这种镜像且当前核心是 `mednafen_psx` 时，
       本次载入自动改用 `pcsx_rearmed_libretro.dll`，标题栏提示；设置里的核心选择保留；
    3. Beetle PSX 区域：从数据轨前 8 MB 找 SYSTEM.CNF 产品号（SLPM/SLUS/SLES），
       在 `Init` 前设 `beetle_psx_region=ntsc-j/ntsc-u/pal`（否则日版盘配美版 BIOS 也进 CD PLAYER）；
    4. PCSX 记忆卡选项值修正：`pcsx_rearmed_memcard1` 必须写 `libretro`（旧值
       `Shared Between All Games` 在新核心是无效值 → `non memcard1 config?` + `memcard 1 is disabled`）；
  - 实测：Silent Hill（PCSX，缓存 616,503,888 B / 262,119 扇区）：`CD-ROM Label: SLPM86192`、
    `memcard 1 is libretro-managed`、BIOS `scph5500`，进到开场 60fps（截图 `_scratch\sh-issue\shot8.png`）；
    SOTN（真实 Mode2/2352，Beetle PSX）：`scph5500` + 汉化版启动画面正常（`_scratch\sh-issue\sotn.png`）；
  - 边界：合成 2352 的 EDC/ECC 全 0，PCSX 不校验、Beetle PSX 会拒绝；要 Beetle 也直接吃 2048 ISO，
    需要算真实 EDC/ECC（未做）；缓存可删，下次重新展开。

- **2026-11-29 第四十三轮：Silent Hill 片头动画没有音乐（2048 提取丢 Form2）**
  - 现象：用户听 Silent Hill 开场动画，应有音乐但完全没听到；
  - 查证：redump SLPM-86192（Rev 1）整盘只有 **1 条 Data/Mode 2 轨**，
    bin = **616,506,240 B = 262,120 × 2352**；而 `TestRoms\PS\SilentHill-JP.iso` =
    **536,819,712 B = 262,119 × 2048**，正好是“每 2352 扇区只取 2048”的比例（2048/2352 = 0.8707）；
  - 根因：PS1 的 **Mode 2 Form 2** 扇区（STR 动画 / XA 音频）每扇区有 2328 B 数据，
    按 2048 提取会丢尾部 276 B/扇区 → STR/XA 音频被截断，画面还能放、音乐没了；
    这是当年把 `F:\NewImage.mdx` 转成 2048 ISO 时的损失（7-Zip/旧解析路径），
    **不是**这轮 2352 适配器造成的；适配器只重包现有字节，**无法恢复已丢的 Form2 数据**；
  - 结论：要恢复音乐，必须拿 **原始 2352 镜像**（CUE+BIN，或含 2352 数据轨的 MDX）重新转换；
    新版 `DiscImageConverter` 已识别 2352 数据轨并原样保留（raw2352 分支），拿到原文件即可；
    若原 MDX 本身就是 2048 重打包，则音轨已永久丢失；
  - 旁证：Saturn 月下 MDX 的数据轨本来就是 2048/扇区（Saturn 盘），所以 Saturn 不受影响；
    PCE 血之轮回的 cue 带 19 条 AUDIO 轨，也不受影响；
  - `TestRoms\manifest.tsv` 的 Silent Hill 备注已改成“2048 提取（丢 Form2/STR-XA）：片头无音乐，需 2352 原盘”。
  - **用户提供 `F:\NewImage.mdx` 后复核**：536,820,400 B = 64 B 头 + 262,119×2048 + 624 B 尾；
    数据区 SHA-256 `DAFE1497…DDE3A75` 与现有 ISO **逐字节相同** → 这份“原始抓取”本身就是 2048 镜像，
    音频在制作 MDX 时已丢，重新转换也救不回；需要 2352 原始 bin/cue
    （redump：616,506,240 B / SHA-1 `37A9938D…5A1AC`）。

- **2026-11-29 第四十四轮：核心/BIOS/存档按机种全称重构 + 迁移**
  - 决定（用户拍板）：记忆卡机种按真机只留**一个卡文件**；核心/BIOS 按机种分；文件夹名统一“厂商+全称”；
    旧文件直接移动（先备份）；同目录多份有效存档由用户选，游戏内存档写回选中那份；即时存档仍放 ROM 同目录。
  - 新布局：
    - `cores\<全称>\core\*.dll`、`cores\<全称>\bios\…`；全称：NINTENDO_GAME_BOY / NINTENDO_GAME_BOY_COLOR /
      NINTENDO_GAME_BOY_ADVANCE / NINTENDO_DS / NINTENDO_3DS / NINTENDO_ENTERTAINMENT_SYSTEM /
      SUPER_NINTENDO_ENTERTAINMENT_SYSTEM / SEGA_MEGA_DRIVE / SEGA_SATURN / NEC_PC_ENGINE / NEC_PC_ENGINE_CD /
      SONY_PLAYSTATION / SONY_PLAYSTATION_PORTABLE；
    - 卡类：`saves\SONY_PLAYSTATION\memorycard1.mcd`（128 KB）、`saves\SEGA_SATURN\memorycard1.sav`（32 KB）、
      `saves\NEC_PC_ENGINE_CD\memorycard1.sav`（2 KB）；PSP 整张 `memorystick1`；3DS 整个 `user\Azahar`；
    - 电池/芯片类：`saves\<全称>\<ROM 名>\save1.sav`（RTC `save1.rtc`）；NDS 由核心写 `<ROM>.sav`。
  - 代码：新增 `StorageLayout.cs`、`SaveFiles.cs`、`SavePickerForm.cs`；`CoreRegistry` 递归扫描/安装新路径；
    `MainForm` 的 SaveDirFor/SetupSram/PrepareSaveSelection/BIOS 系统目录全部改新布局；旧扁平 cores、`system\`、
    `saves\Native\...` 保留只读回退。
  - 存档选择：尺寸校验 + 全 0/FF 记为空存档；多份**有数据**的存档弹窗选择，选中路径就是 `_sramPath`，
    保存写回该文件；尺寸不对弹“存档 N 无效”，另建 `saveN.sav` 不覆盖。实测 GBA 两份非空存档 → 选择框；
    选第二份后关闭，只有 `save2.sav` 的 mtime 变化，`save1.sav` 不变。
  - 3DS：Azahar 用 `citra_use_libretro_save_path=LibRetro Default` + `citra_use_virtual_sd=enabled`，
    保存目录 `saves\NINTENDO_3DS\user`；核心生成 `Azahar\{nand,sdmc,sysdata}`。卡带 ROM 存档实测在
    `sdmc\…\title\00040000\0008b400\data\…`（Title ID 目录），extdata/系统数据在 `nand`；导出/导入按 Title ID 即可，
    不需要区分卡带/数字版。迁移时旧的 per-game `Azahar` 目录按 Title ID 合并到 user，冲突保留较新。
  - 迁移：`tools\MigrateStorage.ps1` 已执行；备份在 `notes\backups\storage-20261129_082923\`（含 Native/MemoryCards/system）
    和 `notes\backups\3ds-pergame-*`。PS/SS 卡文件、PSP memorystick、3DS user 均已生成；旧 `saves\Native` 暂留作对照。
  - 实测：GBA/NDS/PS/SS/PCE-CD/3DS 载入正常；PS/Saturn 卡在正常关窗时 mtime 更新；3DS 标题正常、user 目录生成。
  - 待办：记忆卡管理器（读卡/识别机种/按游戏导出导入/容量与重复校验，用户已列要求）；工具里少数硬编码
    `cores\xxx.dll` / `system\` 的测试脚本还没逐个改；旧 `saves\Native` 可在确认后删除。
  - exe：`565,248 B`，SHA-256 `464CD65F89F34388ECC62B046E873E6E0F4275B199CE77AC813BAE05068CF5FF`（2026-11-29 08:38:55）。
- **2026-11-29 第四十五轮：PS1 双端口记忆卡选择**
  - PS 设置页改成 **1 号口 / 2 号口** 两张卡（各自可浏览 128 KB `.mcd/.mcr/.sav`），
    设置键 `psmemcard` / `pscard2` 持久化；默认 `saves\SONY_PLAYSTATION\memorycard1.mcd`、`memorycard2.mcd`。
  - 核心接线：
    - PCSX-ReARMed：`memcard1=shared`、`memcard2=shared`，载入前把选中的两张卡复制成
      `pcsx-card1.mcd` / `pcsx-card2.mcd`，关窗时再复制回选中的卡文件（实测两个文件都生成/回写）；
    - SwanStation：`Card1Type=Shared`、`Card2Type=Shared`，文件 `duckstation_shared_card_1/2.mcd`；
    - Beetle PSX：仍是 libretro 单卡 SaveRAM，**只有 1 号口生效**（口2 留待核心支持）。
  - `config\settings.txt` 已写入 `psmemcard` / `pscard2`；PS 页布局改成两口 + 新建/清空/状态。
  - 未完成：记忆卡管理器（读卡/识别机种/按游戏导出导入/容量与重复校验）还没做；
    工具里少量硬编码旧 `cores\xxx.dll` 的测试也还没逐个改。
  - exe：`567,296 B`，SHA-256 `D8FD596CB78D6C0F25D71BE78E6EBC5B0A4CFFDBFAF3CECF195C4ADD2AC54D95`（2026-11-29 08:45:37）。
- **2026-11-29 第四十六轮：工具/验收脚本路径修正 + 双端口边界**
  - 工具与验收脚本统一到新布局：`SsAcceptance.ps1`（核心/BIOS）、`PspAcceptance.ps1`、`NdsAcceptance.ps1`、
    `MenuLayoutTest.cs`、`PadMapTest.cs`、`PadMaskTest.cs`、`PsControllerTest.cs`、`NdsLinkProbe.cs`、
    `run-mb-matrix.ps1`、`check-bios.ps1`、`InstallClassicCores.ps1`（改成按机种目录安装）、`tools/README.md`；
    `LibretroCore.Load` 现在会从 `cores\<机种>\core\*.dll` 自动推导同机种 `bios\`，直接跑探针/测试也不用再手设系统目录。
  - `SsAcceptance.ps1` 重新跑：**PASS 18/18**（核心/BIOS/帧率/按键/设置/即时存档）；
    `SsSettingsTest`、`SettingsTabsTest`、`MenuLayoutTest`、`PsControllerTest` 均恢复通过。
  - 双端口边界：只有**原生双记忆卡口**的 PS1（以及未来 PS2）在设置页提供 1/2 号口；
    Saturn / PCE CD 是主机内置后备内存（原生单卡），保持单卡文件，不做双口 UI。
  - exe：`567,808 B`，SHA-256 `A75CBBD67EE08A69C72403FFC1FC4A2D474B51C6D38617C907DECF28E97720C6`（2026-11-29 08:51:44）。
- **2026-11-29 第四十七轮：记忆卡管理器（PS1 单存档 + 整卡）**
  - 新增 `src\Ps1Card.cs`（PS1 128 KB 卡文件系统：15 个 8 KB 块、目录项 0x51/0x52/0x53/0xA0、
    `.mcs` 128 B 目录帧 + 数据块）和 `src\MemoryCardManagerForm.cs`。
  - 设置 → PS1 页新增“记忆卡管理器…”，可列出 PS1 卡内每个存档（名字/块数/大小/空闲块），
    导出选中存档为 `.mcs`，导入 `.mcs` 到卡；导入前检查：
    - 同名存档 → 拒绝覆盖；
    - 需要块数 > 空闲块 → 报“空间不足（需要 N 块，只剩 M 块）”；
    - 整卡备份/恢复、新建空卡（写卡前自动 `.bak_时间` 备份）。
  - SS/PCE CD 等非 PS1 卡：能识别类型（32 KB Saturn / 2 KB PCE CD / 8 MB PS2），
    当前只支持整卡备份/恢复；按游戏导出/导入要各自的后备内存文件系统，尚未实现（不冒充已支持）。
  - 自测 `tools\Ps1CardTest.exe`：空卡 15 块 → 导入 1 块 → 列表 1/空闲 14；重复导入被拒；
    15 块存档在剩 14 块时被拒；14 块存档成功；导出 `.mcs` 8320 B。
  - 设置页回归：`SettingsTabsTest` 74 项、`SsSettingsTest` PASS。
  - exe：`577,024 B`，SHA-256 `1C07676BE3579993E2632F7EFB077C29FE438B26120818587A9A86AD1907A22C`（2026-11-29 08:56:39）。
- **2026-11-29 第四十八轮：Saturn 后备内存管理器 + 扩展卡结论**
  - 新增 `src\SaturnCard.cs`：Saturn 后备内存卷（内置 32 KB / 扩展 512 KB `.bcr`）文件系统，
    支持按块解析（块 0/1 保留、块大小由 "BackUpRam Format" 重复次数决定、存档首块 0x80 标签、
    名字 11 B/注释 10 B/长度/块列表），导出/导入单个 `.BUP`，按空闲块检查容量、同名拒绝。
  - `MemoryCardManagerForm`：PS1 之外增加 Saturn 分支（列表/导出 `.BUP`/导入 `.BUP`），卡选择列表加入
    `saves\SEGA_SATURN\*.bcr`；PCE CD 2 KB 没有标准目录，仍只支持整卡备份/恢复。
  - 自测 `tools\SaturnCardTest.exe`：32 KB 空卷空闲 510 块；导入 100 B 存档占 3 块；导出 `.BUP` 164 B；
    同名再次导入被拒。
  - Saturn 扩展卡调研：Backup RAM（512 KB/1 MB/2 MB/4 MB）、Extended RAM（1 MB/4 MB）、
    ROM 卡（KOF'95、Ultraman）、NetLink 调制解调器、Video CD/MPEG 卡。
    必要的是 1 MB/4 MB 扩展内存（已通过 SS 设置“卡带”下拉实现）和 Backup RAM（存档容量，核心 `backup` 选项 + `.bcr`）；
    ROM 卡只有两款游戏且需要原卡数据、NetLink/Video CD 不影响游戏，暂不实现。
  - exe：`582,144 B`，SHA-256 `2F08A4F66D8EB4771EF21996C5627048C08CA1DFD141FBEA781AA3856FCA13E9`（2026-11-29 09:01:16）。
- **2026-11-29 第四十九轮：每机种倒带开关/时长 + 容量估算**
  - 倒带快照**只在内存**（`List<RewindSnapshot>` + 后台压缩队列），不写盘；关窗时新增 `ClearRewindHistory()`
    清空列表/队列/输入历史，进程退出即释放。
  - 每个机种设置页底部新增“倒带”组：启用开关 + 5/10/30/60 秒（下拉项直接显示该机种/时长的估算占用），
    并注明“仅运行游戏时占用内存，关闭游戏/程序自动释放”。设置键 `rewind_on_<机种>` / `rewind_sec_<机种>` 持久化。
  - 快照间隔 12 帧 = 5 张/秒；容量按实测 GZip 后快照大小估算（PS 270 KB、SS 156 KB、SFC 28 KB、
    PCE-CD 8.4 KB、GBC 5.6 KB、GBA 3.7 KB、PCE 3.5 KB、MD 1.6 KB、FC 1.4 KB）。
  - NDS/3DS/PSP 原实现就不支持倒带（状态 6.5 MB/8 MB/80 MB 级），设置页显示“该机种暂不支持”。
  - 代码：`MainForm` 增加 `_rewindEnabled/_rewindSeconds` 与 `ApplyRewindFor`；`StartRewind` 检查开关；
    快照上限改为 `秒数×5`；`SystemSettingsForm` 增加每页倒带区与结果字典。
  - 回归：`SettingsTabsTest` 74 项、`SsSettingsTest` PASS；截图 `tools\bin\_scratch\ss-settings\tab-ss.png`
    显示 SS 页“启用倒带 / 10 秒（约 7.5 MB）/ 仅运行游戏时占用”。
  - exe：`585,728 B`，SHA-256 `A8C5DC3BDF6E0C0C36EDB1DB82DCAD4FD94FDDD4AB02F8EC7154FF8A69103D53`（2026-11-29 09:05:20）。
- **2026-11-29 第五十轮：补全 NDS/3DS/PSP 倒带**
  - `Platforms.SupportsRewind` 全部机种 true；新增 `RewindRate`：轻量 5/s、PS/SS 1/s、NDS 2/s、3DS/PSP 1/s
    （快照间隔 = 60/rate 帧，容量上限 = 秒数×rate）。
  - 大状态机种（PS/SS/NDS/3DS/PSP）走后台压缩队列；队列上限 PSP 1、3DS 2、其他 3 份，
    压缩跟不上时丢最旧，避免 3DS 8 MB / PSP 128 MB 序列化缓冲堆积。
  - 设置页不再对 NDS/3DS/PSP 置灰；估算按实测压缩快照：NDS 10 KB（2/s）、3DS 8.2 MB（1/s）、
    PSP 130 KB（1/s）；PSP 额外标注约 128 MB 序列化缓冲（不累积）。
  - 实测（8 秒，`RETROTOOL_PERF_LOG=1`）：NDS 60fps、snaps 正常增长；3DS 能记录快照（8 MB/张）；
    PSP 60fps、能记录快照；关闭仍 `ClearRewindHistory()`，仅内存占用。
  - exe：`586,752 B`，SHA-256 `C65EFBD6BB8128C6A5E36F3B484E9A3F940C0FA6D379637A6DE8BE9850CE150E`（2026-11-29 09:25:06）。
- **2026-11-29 第五十一轮：联机模式自动禁用倒带**
  - 新增 `Platforms.IsNativeTwoPlayer`（FC/SFC/MD/PCE/PCE-CD/PS/SS：原生双手柄，联机不涉及）。
  - 新增 `MainForm.RewindBlockedByLink()`：GBA 联机线（`_linkMode != Off`）、NDS 本地无线（`_ndsLinkRole > 0`）时返回 true；
    其它非原生 2P 机种按各自联机状态扩展。
  - `StartRewind` 拒绝并提示“联机模式下已禁用倒带”；`RewindTick` 若联机中途开始会停止倒带；
    快照记录循环也跳过，不再占内存。
  - 设置页 GBA/NDS 的倒带估算后追加“联机时自动禁用”；原生双手柄机种（PS/SS/FC/SFC/MD/PCE）不受影响。
  - exe：`586,752 B`，SHA-256 `5FE45314AA7474FB00A88AD1ECEF8A3E5024819A4273F499AFFB35B373F25A16`（2026-11-29 09:26:33）。

- **2026-11-29 第五十二轮：功能矩阵 + 核心选项捕获**
  - 新增 [6-功能矩阵.md](handover/6-功能矩阵.md)：逐机种/核心列出 **适配 / 兼容 / 无必要 / 预留占位**，
    选定改造主核心（mGBA、melonDS、Azahar、PPSSPP、Mesen、Snes9x、Genesis Plus GX、Beetle PCE、
    Beetle PSX、Beetle Saturn），并明确跨机种红线（PS 的 A/B/X/Y、PS1 记忆卡/存档类型不能套到别的机种）。
  - `LibretroCore` 新增核心选项定义捕获：`SET_CORE_OPTIONS`/V2 回调解析，`CoreOptions` 列表；
    正常启动仍返回 v0（不改变现有行为），只有 `RETROTOOL_CAPTURE_CORE_OPTIONS=1` 时声明 v1 供探针读取。
  - 新增 `tools\CoreOptionsProbe.exe`：实际读出各核心选项数（mGBA 13、melonDS 25、Azahar 33、PPSSPP 72、
    Mesen 24、Snes9x 43、GPGX 62、Beetle PCE 42、PCSX 53、Beetle PSX 57、SwanStation 113、Saturn 34），
    明细写 `notes\core-options-*.txt`，作为后续专业设置的数据源。
  - 设置页架构未改；键位/摇杆仍在“按键设置”窗口。下一步按矩阵做“专业核心选项页 + 简易页预设”。
  - exe：`589,824 B`，SHA-256 `AF9B4CACCB5D8C7796FB5FCB124735769FA68D0A8DFFF144FA9E2BE5873A013B`（2026-11-29 10:58:44）。

- **2026-11-29 第五十三轮：纠正 PS/任天堂手柄 ABXY 误映射**
  - 问题：以前把 Xbox 的 A/B/X/Y 按同名套到 PS/任天堂手柄，物理位置错位（PS 的 ○ 在东、× 在南、△ 在北、□ 在西）。
  - 修正：
    - PS/PSP 的按键列表顺序改为 **△○×□**（不再出现 A/B/X/Y 字样）；`LabelFor` 输出 ○/×/△/□ 全名；
    - 新增 `GamepadMapping.CreateDefaultFor(platformId)`：PS/PSP 与 GB/GBC/GBA/FC/SFC/NDS/3DS 按真机物理位置交换 A/B、X/Y；
    - 旧 `gamepad-*.txt` 若仍是 Xbox 同名默认，首次加载自动迁移（只迁移完全默认的配置，用户自定义不动）；
    - Key Settings 的新建/重置/2P 默认都改用按机种默认。
  - 验证：`padprobe` 输出 PS 顺序“△ ○ × □”，PS 默认手柄 `a=B, b=A, x=Y, y=X`；`KeySettingsTest` 31 项通过。
  - 说明：MD/SS/PCE 的默认手柄映射暂未改（各自键位布局不同，需单独确认后再动），避免再次拍脑袋。
  - exe：`590,336 B`，SHA-256 `D21FF04ABA9EA3D2943C13D1F7CA0429955E6D1BD6397C2A9DE46CC10D7C0211`（2026-11-29 11:10:26）。

- **2026-11-29 第五十四轮：专业核心选项页**
  - `LibretroCore` 正常启动也声明 `GET_CORE_OPTIONS_VERSION=1`，捕获核心 `SET_CORE_OPTIONS` 定义（`CoreOptions`）。
  - 新增 `CoreOptionStore`（`config\core-options\<机种>.txt`）与 `CoreOptionsForm`：按分类列出核心全部选项，
    只保存与默认不同的覆盖值；支持“恢复核心默认”。
  - 设置 → 每个机种页新增“专业核心选项…”按钮（`CoreOptionsForm`）；载入 ROM 时在核心 Init 前下发覆盖值，
    优先级高于机种手写选项；界面注明“下次载入生效”。
  - 设置页架构未变，键位/摇杆仍在“按键设置”窗口。
  - 验证：`CoreOptionsUiTest ps` 打开 PCSX 选项页（112 个控件）；GBA/PS 冒烟正常。
  - exe：`595,456 B`，SHA-256 `01C9CC53194D7FACDBFED4E9E9B1D44B4D6F280DC37BED126F591818FBB2B713`（2026-11-29 11:20:16）。

- **2026-11-29 第五十五轮：扫描线 + 简易设置开关**
  - 总设置新增“扫描线”（关/轻/中/强，0/25/50/75），设置键 `scanlines`；`OnPaint` 在游戏画面上叠加水平暗线，
    实测 GBA 大窗口 59.9fps、0 长帧；不改变核心渲染/存档。
  - 总设置新增“简易设置（隐藏专业核心选项入口）”，设置键 `settingssimple`；简易模式下每个机种页不显示
    “专业核心选项…”按钮，专业模式才显示。
  - 专业核心选项页保持每机种弹窗，键位/摇杆仍在“按键设置”窗口。
  - 回归：`SettingsTabsTest` 74 项、`SsSettingsTest` PASS。
  - 未完成：每机种预设（原汁原味/清晰/CRT/低延迟/低配）、主题皮肤、预留占位灰置、逐机种回归。
  - exe：`596,992 B`，SHA-256 `B3743E2571C9B4C47D6A450077F724EC267DD58C7148704E4B889BF87A475F36`（2026-11-29 11:21:43）。

- **2026-11-29 第五十六轮：每机种预设 + 预留占位**
  - 倒带区新增“画面预设”（原汁原味/清晰/CRT/低延迟/低配）+“应用预设”：
    预设只清理自己管理的核心选项键，不动用户其它专业设置；CRT 同时把扫描线设为 50%，其余设 0。
  - 预留占位：每机种倒带区灰字注明当前核心不支持的功能（GB/GBA 内部分辨率、SS 宽屏/高清、
    PS1 纹理替换/shader、NDS 宽屏、3DS 通用 shader、PSP 通用 shader 等），不写“已支持”。
  - 预设控件放在倒带 GroupBox 第二行；实测 `SsSettingsTest` 运行时子控件 7 个（含预设/占位），
    截图工具在布局前截取会只看到第一行，这是截图时序问题，实际窗口布局完整。
  - 回归：`SettingsTabsTest` 74 项、`SsSettingsTest` PASS。
  - exe：`600,064 B`，SHA-256 `41C8650B775D2865D0417854C95CDD472DE97EB5964602545572B07F6BD3EBA7`（2026-11-29 11:23:34）。

- **2026-11-29 第五十七轮：全机种回归 + 设置页布局收口**
  - 13 个机种/形态冒烟（各 10 秒）：GBA/GB/GBC/NDS/FC/SFC/MD/PCE/PCE-CD/PS/SS 均为 59.6–60.4fps；
    PSP 57.8fps；3DS 38.9fps（Azahar 本机基线，非本轮回退）。
  - `SsAcceptance.ps1` 重新 PASS 18/18（核心/BIOS/帧率/按键/设置/即时存档）。
  - 设置页布局：核心选择行上移到 y=460，“专业核心选项…”按钮放在核心下拉右侧；倒带组固定在 y=548，
    预设/应用/容量估算收进第一行，避免第二行被标签页底部裁掉；预留说明改为按钮 ToolTip。
  - 所有机种载入正常；专业选项、简易模式、扫描线、预设均保留。
  - 未完成：主题皮肤（深浅色/机种主题）尚未做；下一轮处理并做最终文档/验收。
  - exe：`600,576 B`，SHA-256 `13EECA13A9CF6EE7A73D2A9B620D739B17389C12E9B3232CAAD2ED6386980987`（2026-11-29 11:31:24）。

- **2026-11-29 第五十八轮：界面主题（设置页）+ 收尾**
  - 总设置新增“界面主题”（浅色/深色/机种主题），键 `theme`；`ThemeManager` 递归应用到设置窗口；
    机种主题按当前机种取低饱和强调色。
  - 主窗口也尝试应用主题（菜单渲染器/颜色）；受 WinForms MenuStrip 专业渲染器限制，深色菜单效果不稳定，
    设置窗口的深浅色是确定的；后续若要彻底换肤，需要自绘菜单/ToolStrip 渲染器。
  - 全机种回归见第五十七轮；本轮未改核心行为。
  - exe：`604,160 B`，SHA-256 `9717D11DE4BDE0128A5EE95579BBFA32907FB270D181114F1C66C48D39215C55`（2026-11-29 11:34:22）。

- **2026-11-29 第五十九轮：设置页 UI 自动布局审计与修复**
  - 新增 `tools\UiAudit.exe`（源码 `tools\UiAudit.cs`）：实例化设置窗口，逐页检查越界、控件互相遮挡、
    文字超出控件宽度；报告 `notes\reports\ui-audit-20261129.txt`。
  - 首轮发现 43 个问题：倒带组宽 1100 超出 712 宽的标签页；预设/时长下拉互相压 47%；核心状态文字越界；
    主题下拉超出页宽；NDS 帮助按钮压“清除”；PSP 帮助按钮压 Fast Memory/补帧复选框；3DS 自由布局复选框越界。
  - 修复：设置窗口高度 760、标签区 660；倒带组收窄到 680，预设/时长/应用/估算重新排位；
    核心选择行上移；专业选项按钮放到核心下拉右侧；主题下拉改到 500；帮助按钮移到右边缘未占用区；
    3DS 复选框缩到 540；估算文字缩短并把“联机禁用/PSP 缓冲”放到占位 ToolTip。
  - 复测：`UiAudit` 从 43 降到 **1**；仅剩 SS 页核心说明 Label 长文本需要省略号（已设 `AutoEllipsis`，
    不再压到其它控件）。`SsSettingsTest` PASS。
  - exe：`603,648 B`，SHA-256 `4E7E466BD994A4EB45EA7649648BBF1547F36266A120BB24867FFFA8A269B725`（2026-11-29 11:39:35）。

- **2026-11-29 第六十轮：按键设置/专业选项/主菜单布局审计**
  - `UiAuditExtra` 覆盖按键设置（12 页）与专业核心选项弹窗（10 个核心）：未发现控件重叠/越界；
    仅按键设置“说明”Label 236 宽需 243/249，已改 x=440、宽 250。
  - 主菜单：`MainForm(smoke)` 实例化会阻塞（核心/线程初始化），自动审计未完成；运行截图显示五个顶级菜单
    在窗口宽度内、无重叠。
  - 设置页（`UiAudit`）复测仍为 1 个问题：SS 页核心说明长文本，已 AutoEllipsis，不遮挡其它控件。
  - 报告：`notes\reports\ui-audit-20261129.txt`、`ui-audit-extra-20261129.txt`。
  - exe：`603,648 B`，SHA-256 `EA9B247D464D81C0138907DE8B888E89F6266DA1C653BBE47A9D471B55AA8E8C`（2026-11-29 11:52:48）。

- **2026-11-29 第六十一轮：主菜单/记忆卡管理器/存档选择框审计**
  - 新增 `UiAuditDialogs`：主菜单顶级项/下拉宽度、记忆卡管理器、存档选择框。
  - 结果：主菜单 840 宽内无顶级项越界、无超宽下拉；记忆卡管理器（720×480）、存档选择框（560×300）
    无控件越界/重叠，**DIALOG_ISSUES=0**。
  - 按键设置“说明”Label 宽度从 236 加到 250；`KeySettingsTest` 31 项通过。
  - 设置页 `UiAudit` 仍为 1：SS 页核心说明长文本（AutoEllipsis，不遮挡）。
  - 报告：`notes\reports\ui-audit-dialogs-20261129.txt`。
  - exe：`603,648 B`，SHA-256 `EA9B247D464D81C0138907DE8B888E89F6266DA1C653BBE47A9D471B55AA8E8C`（2026-11-29 11:52:48）。

- **2026-11-29 第六十二轮：专业核心选项窗口重做（用户反馈“所有选项堆叠”）**
  - 根因：核心上报的选项 value 的 label 允许为空（PPSSPP 布尔项多为空），旧 UI 在 label 为空时拼出空字符串，
    下拉框全部空白，看起来像一堵没有区分的选项墙；旧 UiAudit 只查控件越界/重叠，没查数据绑定，所以漏掉。
  - 重做 `CoreOptionsForm`：1080×720；顶部搜索框 + “显示 X / 共 N 项”；按推断分类连续分组
    （CPU/性能、画面、声音、输入、存储、其他），不再按核心顺序来回跳；每行 31px，描述省略号，完整说明放 ToolTip。
  - label 为空时显示 value 本身（如 enabled/disabled）；有 label 时显示“label — value”。
  - 保存/过滤保留未保存值；搜索时先收集当前编辑值再重建；重置仍清空覆盖。
  - 验证：PSP 截图显示 72 项、分类连续、布尔项 enabled/disabled 正常显示；PS 页同样正常。
  - 备份：`notes\backups\CoreOptionsForm-20261129_122704.cs`。
  - exe：`606,208 B`，SHA-256 `C23D8ECAE08B6F111BC3D770A3C42EA4DF4618D04B505EEDC0914CBC52A09CD7`（2026-11-29 12:27:56）。

- **2026-11-29 第六十三轮：专业核心选项 300% DPI 修复（用户实测仍旧效果）**
  - 实际抓运行窗口（PID 3940，`--hwnd` + PrintWindow）确认：窗口只有 1116×823，字体按 300% DPI 放大，
    控件仍是 96 DPI 尺寸，文字互相压住/被裁，看起来“全部堆叠”。不是旧 exe。
  - 根因：`CoreOptionsForm` 没做 DPI 缩放；应用 manifest 是 system DPI aware，WinForms 只放大了字体，没放大控件。
  - 修复：按 `Dpi.Factor` 和屏幕工作区计算 `_scale`，所有 bounds/行高/按钮位置用 `S()` 缩放，
    `AutoScaleMode=None`，动态搜索重建也走同一比例；300% 下窗口约 2904×1936，控件不再互相压。
  - 验证：DPI-aware 截图 `screenshots\coreopt-psp-dpi.png`、`coreopt-ps-dpi.png`；GBA 冒烟正常。
  - exe：`607,232 B`，SHA-256 `EF56A44A7217683350CC5CBCA996BC6CADB971D4E12977A5032BCC13CA3024E7`（2026-11-29 12:34:41）。

- **2026-11-29 第六十四轮：默认模式 + 专业选项中文括号说明**
  - 新增 `RetroPlatform.None`；无 ROM 启动不再默认加载 GBA 核心，标题栏为 **RetroTool（默认模式）**；
    `EnsureCore(None)` 直接返回 true，不创建 `_core`；有 ROM 仍按扩展名识别。
  - 专业核心选项每行增加第二行灰色中文括号：“（中文：译名；说明：功能说明）”；下拉备选项也追加
    “（中文值说明）”，如 `Dynarec (JIT) — JIT（动态重编译，最快）`、`enabled（开启）`。
  - 新增 `CoreOptionText`：600+ 核心键按词表/专有映射生成中文；常见 PSP/PS/SS/NDS/3DS/经典机种选项有专门说明；
    搜索也匹配中文。
  - 300% DPI 下按 `Dpi.Factor` 缩放，窗口约 2904×1936；截图 `screenshots\coreopt-psp-zh.png`、`default-mode.png`。
  - exe：`627,200 B`，SHA-256 `75C3A284868E79A0F2A544A62EFFE6A26D516FAFFF9E5ABEAB98DCFA50AF4B49`（2026-11-29 12:41:16）。

- **2026-11-29 第六十五轮：下拉备选项翻译补齐 + 宽度**
  - 用户反馈：高级设置下拉里“有的翻译有的没翻译”，且文字超出下拉宽度。
  - 扩展 `CoreOptionText` 值表：补入颜色、区域、语言、机型、显示布局、PSP/PS/SS/NDS/PCE/MD 常见值；
    MAC 地址十六进制值显示“十六进制 A”等；无对应翻译的数值显示“数值 X”，专有名词显示中文类别前缀。
  - 下拉框宽度加到 430（基准），并按最长备选项动态设置 `DropDownWidth`（上限 820），避免文字被截；
    去除标签页横向滚动条。
  - 选项行仍为英文原名 + 灰色中文括号；值括号示例：`enabled（开启）`、`Dynarec (JIT) — JIT（动态重编译，最快）`。
  - exe：`643,584 B`，SHA-256 `88367962E84D2E2BAA8723C4178792EA947817EA27D1F448399E04D2851896DF`（2026-11-29 12:46:30）。

- **2026-11-29 第六十六轮：设置页全页 DPI 遮挡复查**
  - 新增 `SettingsShot`（DPI aware）：逐页检查 100% 缩放后的实际控件位置、越界和任意同级控件重叠；
    300% DPI 下发现并修复：
    - 通用设置“界面主题”被缩放模式下拉压住；改为 x=480、宽 90，下拉 x=574，并缩短为“浅色（默认）”；
    - NDS BIOS 状态标签压“添加 BIOS”按钮；宽度 400→300 + AutoEllipsis；
    - PS 记忆卡状态标签压核心选择行；高度 34→26 + AutoEllipsis；2 号口标签加宽、文本框右移；
    - 3DS 动作感应两个 TrackBar 重叠、数值标签压帮助按钮；回正速度下移到 y=300，竖屏下移 y=358。
  - 复测：`SETTINGS_ISSUES=0`（不再有控件重叠/越界）；截图 `screenshots\settings-dpi\general.png`。
  - 仍有的只是长说明文字的 AutoEllipsis 截断，不再压到其它控件。
  - exe：`643,584 B`，SHA-256 `FC847091281FE5340F9D45512B29959CB6F64F62BC978567A528DC5CF51D1316`（2026-11-29 12:51:30）。

- **2026-11-29 第六十七轮：设置页自适应布局（不按固定 300% DPI）**
  - 不再只靠固定坐标：`ApplyResponsiveLayout()` 根据当前窗口/标签页真实像素，动态调整
    左侧导航宽度、标签页宽高、确定/取消按钮位置；标签页 `AutoScroll`，过窄时横向/纵向滚动而不是互相遮挡。
  - 宽控件超出页面时收窄；同一页非容器控件重叠时把下方控件下移；DPi 由 `Dpi.ScaleForm` 决定，
    100%/300% 都跑同一套逻辑，不再假设 300%。
  - 修复通用设置“界面主题”被“缩放模式”压住的根因：主题标签/下拉重新排位并缩短文案为“浅色（默认）”。
  - 修复 NDS BIOS/PS 记忆卡/3DS 动作感应轨道条的 DPI 重叠；长说明用省略号，避免压住控件。
  - 复测：DPI-aware `SettingsShot` 在 100% 与 300% 下 `SETTINGS_ISSUES=0`（无控件重叠/越界）；
    截图 `screenshots\settings-dpi\general.png`。
  - exe：`646,144 B`，SHA-256 `D3AF1E440E996223B2DA4769F3FB286F99CF7D0AD32A8AEE5D997B2831D060C0`（2026-11-29 12:55:19）。

- **2026-11-29 第六十八轮：简易预设移到高级选项下方**
  - 之前把“原汁原味/清晰/CRT/低延迟/低配”放在倒带组里，位置不合理；已从倒带组移除。
  - 现在在“专业核心选项…”按钮下方新增“简易预设”标签 + 预设下拉 + “应用”按钮，位于核心选择行右侧，
    不再占用倒带区。
  - 倒带组恢复为只放倒带开关/时长/容量估算；PS/NDS/3DS 等页面仍无重叠。
  - 截图：`tools\bin\_scratch\ss-settings\tab-ss.png`。
  - exe：`646,656 B`，SHA-256 `E57BFE35E1B01CD92BB377A62845994E9342AB7574B19568DCC4DD6B171F84F7`（2026-11-29 13:00:32）。

- **2026-11-29 第六十九轮：倒带暂停 + 逐帧前后调节**
  - 点按倒带键：立即后退 1 帧；按住超过 180ms 后按 5→120 帧/秒平滑加速。
  - 松开倒带键不再立即恢复游戏，进入“倒带暂停”界面；在暂停界面：
    - 倒带键 / 逐帧倒带键：后退 1 帧；
    - 逐帧键（framestep）：前进 1 帧；
    - 任意其它键：恢复游戏，且先把该键写入核心输入再解除暂停（方向键不会先顿一下）；
    - ESC：用开始倒带前的序列化状态恢复到起点。
  - 兼容不支持逐帧的机种：仍以 1 帧为最小单位通过快照重放实现；不支持倒带的机种仍直接提示。
  - 验证：`RewindBehaviorTest`：点按 1223→1222；暂停步进 back=1221/fwd=1222；D 键恢复且 `keyInjected=True`；
    ESC 取消回到起点。
  - exe：`648,704 B`，SHA-256 `20BB1D9EB995C2DF8057E12C145D8CFB5B8D7E59C1A58EB9EAA231EA79F1F952`（2026-11-29 13:13:58）。

- **2026-11-29 第七十轮：修复测试工具 DragDrop/STA 弹错**
  - 弹窗异常栈中的程序集是 `RewindBehaviorTest`，不是 `RetroTool`；该测试工具缺少 `[STAThread]`，
    创建 MainForm 时触发 `DragDrop 注册失败`。
  - 已给所有会创建 WinForms 的审计/测试工具补 `[STAThread]`：
    `RewindBehaviorTest / SettingsShot / CoreOptionsShot / CoreOptionsUiTest / UiAudit*`。
  - 主程序 `Program.Main` 本来就有 `[STAThread]`，未受影响。
  - 重新运行 `RewindBehaviorTest`：无弹窗，结果 step/pause/resume/cancel 全部正常。
  - exe 仍为 `648,704 B` / `20BB1D9E…F1F952`。

- **2026-11-29 第七十一轮：重机种倒带按快照间隔为最小步长**
  - `Platforms.RewindStepFrames()`：轻量机种返回 1 帧；PS/SS/NDS/3DS/PSP 按 `60 / RewindRate` 返回快照间隔
    （NDS 30 帧，PS/SS/3DS/PSP 60 帧）。未来 PS2/PS3 接入时只要归入重机种/降低 RewindRate，步长自动变粗。
  - 倒带点按、按住加速、暂停界面后退/前进都使用该步长；不再强制逐帧重建大状态。
  - 暂停界面显示“后退/前进 N 帧”，避免让人误以为重机种也是 1 帧。
  - GBA 仍为 1 帧；`RewindBehaviorTest` 仍通过：点按 148→147、暂停后退/前进、D 键恢复、ESC 取消。
  - exe：`649,216 B`，SHA-256 `3D7446F991CB9144CFCCDEFCD8D38056514461C2E0ABFEF3F13AD35011C2DC2D`（2026-11-29 13:19:42）。

- **2026-11-29 第七十二轮：倒带静音 + 快进/变速兼容**
  - 倒带开始即 `FlushAudio()` 清空排队音频；`MuteAudio` 在 `_rewinding` 和 `_rewindPause` 期间都为 true，
    松开倒带后的暂停界面不会再放出残留声音。
  - 倒带前记录 `_speed`/`_fastForward`，恢复或 ESC 取消时还原；倒带期间不再受变速/快进状态干扰。
  - `RewindTo` 快照选择从“严格小于目标”改为“小于等于目标”：落点正好是快照时不再重放最多一整段，
    重机种按 60 帧步长时明显减少重建开销。
  - 重机种仍按快照间隔（NDS 30、PS/SS/3DS/PSP 60）走；轻量机种仍逐帧。
  - 回归：`RewindBehaviorTest` 点按/暂停前进后退/按键注入/ESC 取消全部通过。
  - exe：`649,216 B`，SHA-256 `4CAE733FD0BE5BFF606C444B4E01429BE289DCBD21C628E1AE7DCE0969033D83`（2026-11-29 13:29:43）。

## 2026-11-28 凌晨会话交接（NDS 联机，上一轮）

> **结论：NDS 本地双实例联机已打通（RetroTool 双窗口实测进比赛）。** 用第二个核心
> `cores\melondsds_libretro.dll`（melonDS DS 1.4.0，支持 libretro netpacket），前端自己用 UDP 回环
> 把两个 RetroTool 进程的 802.11 帧互通；**马里奥赛车DS 实测：两实例互见 → 大厅 2/8（P1/P2）→
> CUT OFF → 选 VS/人物/卡丁车/规则 → 同场对局（Desert Hills，两边计时 0:29.054 / 0:29.122，P1 1st、P2 2nd）**。
> 探针（无 UI）也在 Figure-8 Circuit 进过比赛。
>
> - 前端：`RetroTool.exe`（4K 最大化 UI 修复 + 入会音频缓冲 + 默认 base6/max12；base4 手动会固件错误）（含 NDS 联机 + 光标关闭 + 音频缓冲 70ms +
>   ttver 核心门禁），SHA-256 `0FEB9761…`；
> - 联机核心：`cores\melondsds_libretro.dll` = **9,341,174 B**，SHA-256 `0886FB11…`（自适应 6→12ms；v3 入会预算实测 Communication error，已回退）
>   （**自编译** melonDS DS 1.4.0-ttver1-20261128：MP 收包等待默认 8ms、可用
>   `RETROTOOL_MP_RECV_TIMEOUT_MS` 覆盖，版本串带 ttver；详见 `cores\README-melonDS-DS-ttver1.txt`
>   和 [3.3-NDS §2.17](handover/3.3-NDS.md)）；原版 `melondsds_libretro_stock.dll`、上一版二进制补丁
>   `melondsds_libretro_binpatch8ms.dll` 都保留可回滚；
> - **NDS 联机只对 ttver 核心开放**：用户自己导入的原版核心可单机，点联机会被拒绝并提示；
> - 回滚：`C:\dev\_backup-ttcore-20261128_0645\`（exe + src + TT 核心 + 原版 + 构建日志）、
>   `C:\dev\_backup-nds-linkfix-20261128_0100\`、`C:\dev\_backup-nds-link-20261128_0030\`；
> - **2026-11-28 第二轮修复**（详见 [3.3-NDS §2.16](handover/3.3-NDS.md)）：
>   ① 下屏点击白点 = 新核心的 OSD 光标，设 `melonds_show_cursor=disabled` 修掉；
>   ② 卡顿实测是核心 MP 等包 25ms×多次（maxFrame 150ms、fps 52，探针无 UI 也一样）→ 核心补丁 8ms 后
>   maxFrame≈50ms、fps≈60，探针 120 秒跑到赛道（Figure-8，计时正常）；② 2/4/6ms 会 Communication error，8ms 是折中；
>   ③ 联机时音频目标队列 70ms 吸收 50ms 停顿（音乐不断，代价 ~70ms 声音延迟）；④ 帧同步（共享内存锁步）实测会单边 3~10fps/黑屏，已关闭；
> - **2026-11-28 第三轮：卡顿改用帧率判定（用户要求）**，详见 [3.3-NDS §2.18](handover/3.3-NDS.md)：
>   - 探针/前端逐秒输出 `fps / maxFrame / slow+(>20ms 帧数) / gaps+ / audio 欠载+clicks+`；
>   - **本机 TT 核心（8ms）实测并不合格**：加入那几秒 `maxFrame 67~74ms、slow+ 2~11/s`；
>     比赛段 `maxFrame 64~71ms、slow+ 0~3/s`；100 秒最高 **96.8ms**，共 173 帧 >20ms（≈1.7/s）；
>     单实例（没进 MP）才是 `maxFrame ≤8.3ms、slow+=0`；
>   - 传输层加了人为延迟/抖动/丢包开关（`RETROTOOL_NDSLINK_DELAY_MS/JITTER_MS/LOSS_PCT`）：
>     单向 10ms + 8ms 超时 → **Communication error**；10/20ms + 25~40ms 超时 →
>     `maxFrame 302~454ms`，脚本都走不到建组。**只调超时做不了 LAN**；
>   - **每帧 MP 等待预算实验（`RETROTOOL_MP_FRAME_BUDGET_MS`）失败**：12/16ms 加入后 ~10 秒掉线、
>     20ms 连加入都失败，已默认关闭（只留代码）；“截断等待”会破坏握手，和短超时同因；
>   - **自编译核心 vs 8ms 补丁的 A/B（60s 双实例）**：补丁核心 maxFrame 52.8ms / avgMax 27.8ms /
>     slow+122；自编译核心 95.5ms / 42.4ms / 147 → **卡顿仍高于 8ms 补丁版，验收没达标**；
>     换 steady_clock、开 LTO、软件渲染都无改善；源码核对 GitHub main / GitLab HEAD 同为 f394adb、melonDS fork 16f127d（buildbot 同源）→ 差异更可能在编译器/工具链（MSVC vs MinGW GCC）；
>   - **计数器（`RETROTOOL_MP_STATS=1`）定位根因**：JIT 开时每秒约 170 次收包调用、~55 次超时、
>     poll 150~195 万次、**等包总时长约 0.5~0.6 秒/秒**；空闲大厅才低。即卡顿是“等不到包的 8ms 超时”
>     累积，不是丢包/渲染；关 JIT、-O2、LTO、steady_clock 都救不了；
>   - **主表（探针 v3 `4ADD5485…`，60s×3 交错）**：8ms 的 TT 仍比补丁核心差（P1 p99 62 vs 49、
>     >50ms 帧 32~33 vs 5~7；P2 同样 33~34 vs 3~5）；**5ms 的 TT 与补丁核心同级**
>     （P1 p99 44~46、>50ms 8~16；P2 p99 38~45、>50ms 4~11）；
>   - **5ms 稳定性 6×120s**：5 次进比赛且链路到结束，1 次约 90s 掉线（大厅→比赛切换附近）；
>   - **自适应超时定为 base=6ms / max=12ms（超时直接跳到上限）**：`0886FB11…`，9,341,174 B，
>     8 次 120 秒（3+5）全部进比赛且链路到结束；P1 p99 50.2~51.2ms、>33ms 84~90；对照补丁核心
>     p99 49.2、>33ms 89、excess +3~5%，满足 ≤1.10× 相对标准；已装进 `cores\`；
>     固定 5ms（5/6）、6→8 步进（2/3）都因掉线被淘汰；
>   - 环境变量：`RETROTOOL_MP_RECV_TIMEOUT_MS`（起步 6）、`RETROTOOL_MP_RECV_TIMEOUT_MAX_MS`（上限 12）；
>   - **测试互斥**：启动探针/RetroTool 前先跑 `D:\NdsTeam\wait-for-team.ps1`（或轮询
>     `_test-active.flag` + NdsTeam/NdsTeamProbe 进程），双方测试互不干扰；
>   - **互联网目标已澄清**：不是“只做 WFC”，而是**用互联网模拟两台 RetroTool 的本地无线**
>     （虚拟 Wi-Fi 中继，见 3.3-NDS §2.19）；WFC 是另一条独立路线；
>   - **MSVC 走不通**：装好 MSVC 19.51 后，melonDS CMake 缺 `dirent.h`（DIRENT_INCLUDE_DIRS），
>     上游也明确不支持 MSVC；libretro Windows buildbot 本来就是 MinGW GCC；
>   - **能力边界**（见 [3.3-NDS §2.19](handover/3.3-NDS.md)）：DS 本地无线不可能穿公网；
>     补充 §2.28：回包窗口 ≈1ms，互联网 RTT 20~100ms 直接转发必然失败；可选 A LAN / B WFC /
>     C 时间戳翻译中继（研究）/ D 回滚锁步（大工程）；
>     
>     melonDS 单机 LAN 是 ENet 7063/7064 有线模式，与本核心 netpacket 不互通；互联网只能走 WFC
>     （libslirp + Wiimmfi/Kaeru）；我们的 `RTNL` UDP 只能 RetroTool↔RetroTool；
>   - 下一步：不阻塞收包 + 按 RTT 的延迟帧缓冲（LAN 1~2 帧、WAN 3~4 帧），达标线
>     `fps≥59.5、maxFrame≤20ms、slow+=0` 才算“不卡”；
> - **GitHub 发布**：https://github.com/TT-Emulator/TT-Emulator/releases/tag/ttver1-20261128
> - 一键验收：`tools\NdsAcceptance.ps1`（互斥等待 + 180s 双探针 + P1/P2 分位 + 比赛截图，输出 PASS/FAIL）
> - 探针：`tools\Ndstools\bin\LinkProbe.exe`（两进程、脚本化按键/触摸、逐秒 netpacket 收发统计）；
>   证据截图 `_scratch\nds-link-evidence-20261128\`（probe-lobby/p1p2、probe-race/p1p2、ui-lobby/p1p2、ui-race/p1p2、ui-run.log）；
>   RetroTool 真实双窗口：ui3 大厅 2/8（P1 发 14,214 包 / 854 KB、`drop=0 err=0`）；
>   **ui4 进比赛（Desert Hills，0:29 计时）**；脚本 `_scratch\nds-link-ui-test-v3.ps1`；
>   **注意**：那边的“进比赛”是用户手动点的菜单——前端窗口的 PostMessage 键盘注入不可靠，
>   自动化只能驱动探针（无窗口）或需要用户操作；
> - 用法：菜单“工具 → NDS 联机（本机双开：1P + 2P）”，或两个进程加 `--nds-link 1|2 --nds-link-port N --nds-link-token HEX`。
>
> **注意/边界**：只能本机、只能 2 人；联机模式强制新核心，**即时存档与老核心不兼容**（19.5 MB vs 6.5 MB），
> 电池存档 `.sav` 由前端读写、格式一致；联机时屏幕布局固定 top-bottom；2P 存档在 `saves\Native\NDS\<游戏>\P2\`。

## 2026-11-27 夜间会话交接（最新，先读这一节）

> **结论：当前版本已接入 GBA/GB/GBC/NDS/3DS，并已打包给朋友测试。**
> 仓库：https://github.com/TT-Emulator/TT-Emulator （Public）
> Release：https://github.com/TT-Emulator/TT-Emulator/releases/tag/v0.1-test
> 测试包：`TT-Emulator-test-20261127.zip`（约 17.8 MB，含核心，不含 BIOS/ROM/sysdata）。

### 1. 本轮完成（2026-11-27 白天到夜间）

| 项 | 状态 | 位置/说明 |
|---|---|---|
| 菜单重整 | ✅ | 删除“视图”菜单；文件加 ROM 操作/打开历史/重载；游戏加独立单帧步进 |
| 设置窗口 | ✅ | 左侧图标导航 + 按核心显示机种 + 每机种核心选择/PS 记忆卡 + BIOS + 提示改 `?`；不再提供“添加核心”（机种由我们更新）；300% DPI 修复 |
| 机种图标 | ✅ | 每个机种一张真机照片像素化（`assets\icons`，`SOURCES.txt` 有授权） |
| NDS 双屏 | ✅ | 分离式默认转轴 88px（真机 21mm/0.24mm），窗口/触摸/双窗口 |
| 3DS 双屏 | ✅ | 上屏 400×240、下屏 320×240 居中；转轴 56px（与 NDS 分开） |
| 背景图 | ✅ | 设置→总设置；没载入游戏时显示，窗口按图比例自适应；修掉每帧重绘掉帧 |
| 按键设置 | ✅ | 系统键位 + 每机种键盘键；按真机手柄表（GB 无 L/R，GBA 无 X/Y） |
| 手柄 | ✅ | XInput；死区/主方向占优/45° 斜向；3DS 原生摇杆优先 |
| 手柄映射 | ✅ | 每机种一份（`gamepad-<id>.txt`），页面里“按手柄键”捕获 |
| 3DS 摇杆/6 轴 | ✅ | 键盘 T/F/G/H 模拟摇杆（45° 自动）；俯/仰/转动/滚动 + F8 锁定 + 平滑/滑块 |
| 打包 | ✅ | `C:\Users\wxj85\Desktop\TT模拟器`，干净目录三机种冒烟通过 |

### 2. 最终验收

- `MenuLayoutTest` 59/59、`SettingsTabsTest` 35/35、`KeySettingsTest` 26/26、`GamepadTest` 14/14；
- `NdsInputTest` 11/13（2 条前台窗口用例受 Windows 焦点限制，非输入回归）；
- 冒烟：NDS 256×384、GBA 240×160、3DS 400×480；
- `RetroTool.exe` 约 417 KB（不含核心），构建需 Roslyn csc（`build.ps1` 已自动查找）。

### 3. 发布

- README 已重写为当前 GBA/GB/GBC/NDS/3DS 状态；
- 仓库不含 cores/system/BIOS/ROM/存档/测试 exe；
- 测试包 Release 附件 SHA256：`8DABCFFAE244552D9CEE914529D469C9884046593458C21E87EEBF466C874D6F`。

### 4. 下一步

1. Mii 模拟（马车 7 卡在“没有 Mii”）；
2. 3DS 转轴 56px 按具体机型复核（XL/New 3DS 可能 68）；
3. 朋友实测手柄/摇杆/动作感应手感；
4. PSP（PPSSPP）接入；
5. 新 Release 时同步 README 的测试包链接。

> 过程事故：`src\MainForm.cs` 曾被脚本误写为 24 字节，已用 ILSpy 从 20:12 的 exe 恢复；
> 源码备份在 `notes\MainForm-recovered-20261127.cs`，之后构建改用 Roslyn。


## 2026-11-26 会话交接（上一轮）

> **结论**：GB/GBC 第一版完成并用真实 ROM 验收；开机画面做成开关，GB/GBC 的 BIOS 由用户自备
> （放置说明见 [BIOS放置说明.md](handover/BIOS放置说明.md)）；打开 ROM 的爆音已修掉通用场景，
> 个别宝可梦 ROM 的 APU 阶跃按用户决定**冻结不修**；**GB 机型 / DMG 调色板已做成 UI**
> （54 个 mGBA 预设 + SGB 边框），并修掉“核心选项值必须 UTF-8”的坑；GB/GBC/GBA 各跑通
> 113 项存档/倒带回归与 MBC 矩阵长测（GB 另跑 5 分钟浸泡）。
> **设置改版**：总设置 + 17 个机种选项卡，运行 ROM 时只放开当前机种。
> **NDS 已接入**（melonDS 第二个核心）：双屏 256×384、触摸、即时存档；**分离式窗口（真机间距 + 转轴）**、
> **窗口解锁（自由拖动/缩放）**、**Slot-2 GBA 卡联动（苍月+晓月已识别）**；倒带禁用。
> **爆音修复**：GB 的 5ms 平滑按机种门控（GBA/NDS 关闭），GB 侧再收紧到“开局 4 秒 + 真静音≥20ms”，
> 输出改用核心原生采样率 32768；GBA/NDS 已确认正常，**GB 最新听感待用户确认**。
> 联机按用户要求暂停，停在 [3.1.1.2 §3.14](handover/3.1.1.2-联机-锁步移植.md)。
> 详细会话记录：上午 [GB-GBC-handoff-20261126.md](handover/GB-GBC-handoff-20261126.md)；
> 晚间 [NDS与设置-20261126-handoff.md](handover/NDS与设置-20261126-handoff.md)（设置选项卡/NDS/窗口/联动/崩溃+爆音）；
> 深夜 [NDS存档与Slot2-20261126-handoff.md](handover/NDS存档与Slot2-20261126-handoff.md)（电池存档根因/关窗补写/Slot-2 询问/状态卡带校验）。

### 1. 本轮完成

| 项 | 状态 | 证据/位置 |
|---|---|---|
| GB/GBC 加载/运行/声音 | ✅ | 7 个宝可梦 + Wario Land 1/3 等；[3.2](handover/3.2-其他机种.md) |
| 存档 / RTC | ✅ | `saves\Native\{GB,GBC}\`，`.sav` + `.rtc`(48B)，RTC 跨运行前进 26s |
| 即时存档能力 | ✅ | 核心 serialize：GB/GBC 202,816 B、GBA 462,912 B |
| 平台识别/标题/窗口 | ✅ | `[GB]/[GBC]/[GBA]`；窗口按 core av（160:144 / 240:160） |
| GB 机型固定 | ✅ | GB=DMG、GBC=CGB（不用 Autodetect，避免 SGB 256×224 边框） |
| 联机菜单 | ✅ GB 置灰 | `link_menu=False` |
| 开机画面开关 | ✅ | 设置→开机画面；`bootanim=On/Off` → `mgba_skip_bios` |
| 爆音（通用） | ✅ | 设备常开 + 信号触发淡入 + 5ms 阶跃平滑；打开后 300ms 峰值 0 |
| BIOS 校验/安装工具 | ✅ | `tools\check-bios.ps1` |
| **GB 机型 / DMG 调色板** | ✅ | 设置→系统设置→“GB/C”选项卡；54 预设 + SGB 边框；`settings.txt` 的 `gbmodel/gbpal/sgbborders`；证据 [3.2 §3.2](handover/3.2-其他机种.md) |
| **设置改版：总设置 + 机种选项卡** | ✅ | 18 个页签（总设置 + 17 机种）；运行 ROM 只放开当前机种，未载入全可调；`tools\bin\SettingsTabsTest.exe` 38 项全过；见 [1-前端 §4.4](handover/1-前端与框架.md) |
| **长测（存档/倒带/MBC）** | ✅ | GB/GBC/GBA 各 113/113；MBC 10 种矩阵；宝可梦银 RTC 三轮 +10s/轮；[3.2 §3.3](handover/3.2-其他机种.md) |
| **NDS 接入（melonDS）** | ✅ | `.nds` 识别、双屏 256×384、默认直接进游戏、触摸（点画面进过场）、即时存档 6,526,677 B；倒带禁用；[3.3-NDS](handover/3.3-NDS.md) |
| **NDS 分离式窗口 + 窗口解锁** | ✅ | 双屏按真机间距分开画 + 转轴（24/256）；`windowfree=On` 后拖画面移动、自由缩放、不再自动调整；`WM_NCHITTEST` 实测 Off→1 / On→2 |
| **NDS Slot-2 GBA 联动** | ✅ | 苍月+晓月：核心日志 `GBA game code: A2CJ`、`GBA ROM CRC32: BF6AB339`、`.srm` 在 NDS 存档目录；游戏内奖励待玩到商店确认 |
| **NDS 电池存档修复** | ✅ | 根因：`StringToHGlobalAnsi` 把中文存档路径按 GBK 传给 melonDS，fopen 静默失败；改 UTF-8 后中文目录实测写出 `.sav` 8192 B（修复前 0 B）；关窗时补跑 3.2 秒帧，急关也不丢最后一次写入；见 [NDS存档与Slot2](handover/NDS存档与Slot2-20261126-handoff.md) |
| **3DS 双屏 + 3D 显示** | ✅（已用马车7汉化版验收） | 自由布局=双窗口对 3DS 同样生效（上屏 400×240 / 下屏 320×240 居中，共用 `ScreenGeometry`）；视图菜单新增 **3D 显示（3DS）**：关/红蓝/左右并排/交错/反向交错 + 强度 100%/60%，写 `threed`/`threedfactor` → 核心 `citra_render_3d`/`citra_factor_3d`（重载生效）；`tools\bin\ScreenGeometryTest.exe` 18 项全过 |
| **NDS 自由布局 = 双窗口** | ✅ | 设置 → NDS → 屏幕呈现 → **自由布局**（不再是单独复选框）：上屏主窗口、下屏独立顶层窗口，**按画面区同尺寸/水平对齐/贴上屏正下方**（上屏 4:3 无黑边）；视图菜单**下屏无边框**（`ndsbottomchromeless`，Ctrl+拖动移动）/ **下屏全屏**（仅副屏）；鼠标点下屏=触摸；`tools\bin\NdsDualTest.exe` 32 项全过、`tools\bin\NdsInputTest.exe` 13 项全过（变形触摸/焦点按键/失焦音量）；截图 `_scratch\\nds-dual-main.png`、`nds-dual-bottom.png` |
| **NDS 画面自由布局** | ✅ | 设置 → NDS → 屏幕呈现 → 自由布局：两屏各自拖动/拖右下角缩放（解锁比例）、点一下下屏仍是触摸、拖动结束写 `ndsview=Free` + `ndsfreetop/ndsfreebottom`；`NdsLayoutTest.exe` 8 项全过；截图 `_scratch\\nds-free-layout.png` |
| **NDS 排帧/卡顿修复** | ✅ | 核心 59.8 fps 没变，但修前窗口只重绘 47 帧/秒、每秒 8~14 次 31ms 帧间隔；改成 `FrameDone` 每帧 `PostMessage` 重绘 + `FrameClock` 高精度定时器排帧后：重绘 59.8 fps、最长间隔 17.3ms、0 次 >25ms；GBA/GB 同样受益；证据 `_scratch\\nds-pacing-20261126.txt` |
| **音频启动欠载 + NDS 插值** | ✅/待听感 | 排帧让启动补零 40→80ms（GBA 964 / NDS 2612）；预填盖满缓冲链后 GBA=0、NDS 只剩静音段 1962（`clicks=0`）；98.5 秒核心 PCM（含片头 19–75s）回放层 `clicks/dropped=0`，有声段仅 1 处正常切换断流；默认 `Cubic`+`16-bit`，设置里可改 None/Cosine/Cubic；**是否压住“毛”要用户耳朵定**，见 [handoff](handover/NDS音频毛爆-20261126-handoff.md) |
| **NDS 载入时问 Slot-2** | ✅ | 弹窗 [选择…/不插卡/插卡并启动/以后不再询问/取消]；`settings.ndsgbaask` 默认 On，可在 NDS 页改回；`tools\bin\Slot2PromptProbe.exe` 实测 PROMPT=ok / CLICKED=插卡并启动 |
| **即时存档的 Slot-2 校验** | ✅ | 状态格式升 v4，每槽位记当时的 GBA 卡；配置不一致拒绝读档并给出改回来的步骤（原来直接崩） |
| **GB 5 分钟浸泡** | ✅ | 工作集 53~66 MB 稳定、句柄 425~433、干净退出、`.sav` 8192 B；`_scratch\gb-soak\gb5min.csv` |
| **修“空窗口打开 ROM 直接消失”** | ✅ | 根因：没载入游戏时 `SaveSram → GetSaveRamSize → retro_get_memory_size` 在 mGBA 里空指针（0xC0000005，WER 报 mgba_libretro.dll）；已加 `_loaded` / `HasGame` 守卫；5 条加载路径全过（`tools\bin\CrossCoreTest.exe`） |
| **修 GBA/GB 爆音** | ✅ | ① GB 的 5ms 平滑被套到 GBA（2.5s 227 次 ramp）→ 按平台门控 + 原生采样率 32768；② GB 自己整局都在平滑（20s 1232 次 ramp/36 次淡入）→ 收紧到“开局 4 秒 + 真静音≥20ms”；修后 GBA `ramps=0`、GB `ramps=1`（Pokemon Silver 4）、录音单样本尖峰 0；[1-前端 §4.0.1](handover/1-前端与框架.md) |
| 联机 | ⏸ 暂停 | §3.14：`XFER_X2=0` 后街霸能到 “Please wait”，1613 拍仍断 |

### 2. 当前资产 / 回滚点

| 项 | 值 |
|---|---|
| 前端 | `RetroTool.exe` = **299,008 B** @2026-11-26 22:0x（每次 `build.ps1` 的 SHA 会因 PE 时间戳变化，别拿哈希比对，认大小+时间，含 NDS 存档路径 UTF-8 修复 + 关窗补写 + Slot-2 载入询问 + 状态 v4 卡带校验 + 每帧重绘/高精度排帧；上一版 294,400 B `DADD7555…`） |
| 核心 | `cores\mgba_libretro.dll` = 3,004,545 B，`472DCAC2…`（GB/GBC/GBA）；**本次没改 mGBA** |
| NDS 核心 | `cores\melonDS_libretro.dll` = **3,726,336 B**，SHA-256 `E173CF78…`（melonDS 0.9.3，buildbot 2026-11-25；zip `AD9EBD26…`） |
| NDS BIOS | `system\bios7.bin` 16,388 / `bios9.bin` 32,768 / `firmware.bin` 262,144（用户 dump；缺了用 FreeBIOS） |
| 核心备份 | `cores\mgba_libretro_gbrtc_20261126_1821.dll`；源码 `C:\dev\_backup-gbrtc-20261126_1825\` |
| 前端备份 | `C:\dev\_backup-nds-pacing-20261126_2152\`（**排帧修复后**：exe + `src\*.cs`）、`C:\dev\_backup-nds-save-20261126_2123\`（**存档修复前**：旧 exe + `src\*.cs` + 测试源）、`C:\dev\_backup-nds-20261126_2005\`（NDS 接入后）、`_backup-menutabs-20261126_1946\`（设置改版前）、`_backup-gbpal-20261126_1923\`（调色板前）；NDS 之前的 exe 在 `_scratch\\RetroTool_before_nds.exe` |
| 配置 | `linkmode=Off`、`bootanim=On`、`gbmodel=Auto`、`gbpal=Grayscale`、`sgbborders=On`、`ndslayout=Top/Bottom`、`ndstouch=Touch`、`ndsboot=On`、`ndsview=Split`（可选 Free）、`ndsfreetop/ndsfreebottom`（自由布局矩形）、`ndsdual=Off`（可选 On，下屏独立窗口）、`ndsbottom=`（下屏窗口位置）、`ndsgba=`（上次用的 GBA 卡）、`ndsgbaask=On`（载入 NDS 时问要不要插卡）、`ndsinterp=Cubic`（NDS 音频插值）、`windowfree=Off` |
| 文档 | [3.3-NDS](handover/3.3-NDS.md)（新）、[3.2](handover/3.2-其他机种.md)（§3.2/§3.3）、[1-前端 §4.4/§4.5](handover/1-前端与框架.md)、[BIOS放置说明](handover/BIOS放置说明.md) |
| 测试脚本 | `tools\bin\NdsSpeedTest.exe`（真实 MainForm 的帧率/排帧/音频实测，`--secs N`）、`tools\bin\NdsSaveFlowTest.exe`（真实 MainForm 里跑 NDS 存档落盘，`--name/--nostate/--wait`）、`tools\bin\Slot2PromptProbe.exe`（起真 exe 验证 Slot-2 询问框）、`_scratch\nds-save-verify.ps1`（中文/英文目录 + 急关窗三组对照）、`tools\bin\CrossCoreTest.exe`（启动路径/菜单路径/跨核心加载矩阵，5 条）、`_scratch\gbpal-test.ps1`（调色板/机型）、`_scratch\gb-ui-click.ps1`（驱动设置对话框）、`_scratch\gb-mbc-smoke.ps1`（MBC 矩阵）、`_scratch\gb-long.ps1`（长测）、`_scratch\gb-soak.ps1`（浸泡）、`_scratch\nds-touch-test.ps1`（NDS 触摸）、`tools\bin\SettingsTabsTest.exe`、`tools\bin\StateFileTest.exe` |

### 3. 已知限制（诚实清单）

- **宝可梦金/银/水晶**：打开后 +0.2s/+0.5s 的 GB APU DAC 上电 DC 阶跃（0.16 满幅）。
  前端已压到 0.04（金/银）；水晶 +0.5s 音乐中仍有一次 0.16。
  **2026-11-26 用户决定：不修**（改核心怕引入新问题），记录为已知限制。
- GB/GBC 开机画面需要自备 BIOS（CRC 必须过 mGBA 白名单）；没有时核心自动跳过。
- GB 调色板只影响“非彩色”的 GB 卡（GBC 卡用游戏自带调色板）；**GBC 色彩校正**没有对应
  libretro 选项，未做；单卡带 override（`gb.override.<crc>`）未暴露。
- SGB 现在可手动选机型 + 开关边框（256×224），但没有 `sgb_bios.bin` 时只是渲染外壳，
  **SGB 增强/音源未验证**。
- 商业 ROM 长测只做到“存档画面/RTC/电池存档大小”；**游戏内存档菜单多圈、通关**仍未自动化。
- **NDS**：电池存档**落盘已修好**（根因是中文路径按 GBK 传给核心，fopen 静默失败；现改为 UTF-8，中文目录实测 8192 B），
  但“游戏内存档→关窗→再开→续关”这一圈还要用户用手上 ROM 再确认；Slot-2 只验证到
  “核心真的挂上 GBA 卡”（日志/CRC/.srm 路径），苍月的游戏内奖励要玩到商店才能确认；Slot-2 是全局设置、
  不是按游戏记忆，GBA 卡 .srm 还没做回读验证；分离式间距固定 24/256；窗口解锁后的位置/大小不跨启动保存；
  触摸只有鼠标、
  没有真实触摸屏/麦克风/合盖/换屏/无线联机/金手指；DSi 模式无 BIOS 未验；倒带禁用（状态 6.5 MB/次）；
  melonDS 会改写 system\firmware.bin（留 .bak）。
- 换 ROM 的音频设备复用、RTC 落盘、平台分派只在本机验证，没有多设备/多分辨率回归。
- **排帧**：已改成墙钟 16.7ms + 高精度定时器，但没对齐 VRR/显示器刷新；4K/多开/低配还没长测。
  “像不像实机”的最终手感要用户再试一轮（硬指标是重绘 59.8 fps、最长帧间隔 17.3ms）。

### 4. 下一步（按优先级）

0. **PSP 模拟**（用户 2026-11-27 指定）：接 PPSSPP libretro，扩展名 .iso/.cso/.chd/.pbp、单屏 480×272、
   摇杆输入、存档/即时存档、性能验收；详细清单见 [双屏与3DS-20261127-handoff.md](handover/双屏与3DS-20261127-handoff.md) §5。

0b. **3DS 扩展**（用户 2026-11-27 指定，排在 PSP 后；详见同一份 handoff §6）：
   ① CIA→CCI 转换工具集成进前端；✅ 已完成（工具菜单“3DS：CIA 转 CCI…”，638 MB/3.4 s，`CiaConvertTest` 全过）
   ② 真机用户模拟（Mii 编辑器/导入、地区/偏好/时长，供擦肩使用；Mii 数据库 CFL_DB.dat 已有样本）；
   ③ 擦肩模拟（虚拟用户注入 CEC、.rtsp 文件交换擦肩，真实网络擦肩留接口）；
   ④ 外设接入：✅ 第一阶段完成——6 轴（传感器接口 + 鼠标模拟倾斜）、模拟摇杆、麦克风模拟源（关/底噪/噪声）、摄像头图片+MPO 3D 照片；真实麦克风/摄像头采集待做。`PeripheralTest` 27 项全过。

1. **苍月的游戏内奖励**：走到商店确认插晓月后确实出现联动奖励（目前只验到“卡挂上了”）；Slot-2 改按游戏记忆、GBA 卡 `.srm` 回读；
2. **NDS 游戏内存档多圈**：苍月（或存档菜单明确的 NDS 游戏）跑“存档→关窗→再开→续关”，确认 `.sav` 回读（写盘链路 2026-11-26 已修）；
3. 用户 dump 好 BIOS 后：`tools\check-bios.ps1 -Path <dump> -Install`，再验证 GB/GBC/SGB 开机画面；
4. 真实 GB/GBC 游戏内存档菜单多圈（存档→续关→再存档），以及不同 MBC 的电池存档回读；
5. 接新机种前先把 [3-机种与插件](handover/3-机种与插件.md) §2 的能力表做成数据；GBC 色彩校正要先给核心加选项；
6. 排帧：把 16.7ms 墙钟对齐到显示器刷新（VRR/高刷），再做 4K/多开/低配帧时间记录；
7. 继续联机：从 3.1.1.2 §3.14 的“数据阶段 host/join 不对称”接着做。

### 5. 本轮踩过的坑（给下一次）

- **别用听感判断爆音**：用 `_scratch\audio-monitor.exe`（系统回放连续录 + 5ms 峰值 + 墙钟）；
  数字流里的“单样本阶跃”才是爆音，音乐起音不是。
- **`Start-Process -ArgumentList @($path)` 不会自动加引号**：路径含 `&`/空格时必须自己包 `""`。
- **PowerShell 5.1 读 UTF-8 无 BOM 的中文脚本会乱码**：新脚本一律写成 UTF-8 with BOM。
- **mGBA 只认官方 BIOS 的 CRC32**：网上找的 boot rom 放进去会被静默跳过。
- **libretro 核心选项值必须 UTF-8**：`Marshal.StringToHGlobalAnsi` 走系统 ANSI（936/GBK），
  调色板名里的 `↑↓←→` 就对不上核心的 UTF-8 字符串，核心**静默忽略**（不报错、画面不变）。
  已改成 UTF-8；排查这类“选项设了没反应”先看编码。
- **不抢焦点驱动 GUI**：PostMessage 发 F1/WM_KEYDOWN 能开设置；改 ComboBox 要
  `CB_SETCURSEL` + `WM_COMMAND(CBN_SELCHANGE)`，点按钮用 `BM_CLICK`；
  截图用 `PrintWindow` 前必须先 `SetProcessDPIAware()`，否则 300% DPI 下只截到 1/3 窗口。

- **音频的“启发式”必须按机种门控**：GB 的 5ms 阶跃平滑/静音重淡入对 GBA 是灾难（每个音头都触发，
  2.5 秒 227 次），用 AudioPlayer.GapHeuristics 只对 GB/GBC 打开；新机种先关掉再单独验证。
- **采样率别盲目固定 48k**：GBA/GB/melonDS 核心都是 32768，线性重采样会额外失真；默认先用原生率，
  RETROTOOL_AUDIO_RATE_MODE=fixed 回退。音频统计用 RETROTOOL_AUDIO_STATS=1（关闭时写 
otes\audio-stats.txt）。
- **空载时不能问核心要内存/存档**：
etro_get_memory_size(SAVE_RAM) 在 mGBA 没 
etro_load_game 时是空指针，
  会 0xC0000005；用户看到的就是“打开 exe → 菜单载入 ROM → 窗口消失”。修法：LibretroCore.GetMemoryData/GetMemorySize
  在 !_loaded 时直接返回空/0，SaveSram 再按 HasGame 早期返回。复现/回归用 tools\bin\CrossCoreTest.exe - <rom>。
- **melonDS 的 Slot-2 子系统 type 是 1，不是数组下标**：源码 `SLOT_1_2_BOOT = 1`，传 0 会“返回成功但不插卡”；
  确认方法：核心 stdout 里要有 `GBA game code` / `GBA ROM CRC32` / `GBA save file`。
- **窗口解锁的拖动靠 `WM_NCHITTEST` 返回 `HTCAPTION`**：菜单区和边缘缩放热区要排除；
  探测方法：给窗口发 `WM_NCHITTEST`（客户区中心），Off 应得 1、On 应得 2。
- **分离式窗口是前端切帧**：核心仍给 256×384；触摸坐标必须按“下屏实际矩形”反算回帧坐标，
  否则切布局/分离式后点击会偏。

## 项目总目标（每个分项文件顶部都有一份）

RetroTool = **像真机一样的** GBA（后续多机种）模拟器 + 方便游玩/TAS/改 ROM 的工具。
验收以真机/参考实现（mGBA）为基准；**游戏只是验收用例，不是开发手段**——先用测试 ROM + 日志把真值定下来。
完整版见 **[handover\0-项目总目标.md](handover/0-项目总目标.md)**（含交接规则、验收哲学、用户偏好、目录速查）。

## 交接文档规则（摘要，全文在每份文件顶部）

1. 顶部 = 项目总目标 → 上级/范围/同级摘要/跨项信息；
2. 只写本层，细节下沉，不重复子分项；
3. 结论必须带可检验证据（测试 ROM / 日志 / 字节数 / 时间）；
4. 改完更新本层，跨层才动上层；
5. 文件名带层级编号，越深越具体、越容易过期；
6. 过期内容删掉或标废弃，历史进 `_scratch\HANDOFF-archive-*.md`。

## 文档地图

| 层级 | 文件 | 内容 |
|---|---|---|
| **L0** | [0-项目总目标.md](handover/0-项目总目标.md) | 项目是什么、总目标、验收哲学、用户偏好、分项地图、规则全文 |
| L1 | [1-前端与框架.md](handover/1-前端与框架.md) | WinForms 外壳、libretro 加载、窗口/音频/设置、构建与回归 |
| L1 | [2-扩展功能.md](handover/2-扩展功能.md) | 存读档、变速/逐帧/倒带、内存修改；ROM 魔改入口（跨机种通用，做不到就灰掉） |
| L2 | [2.1-ROM魔改工作台.md](handover/2.1-ROM魔改工作台.md) | 点像素取图块/精灵/文本/贴图 → 预览替换 → 临时 ROM + 10 版回滚 → 导出（规划） |
| L1 | [3-机种与插件.md](handover/3-机种与插件.md) | 机种能力契约、插件化设想、平台列表 |
| L2 | [3.1-GBA核心.md](handover/3.1-GBA核心.md) | mGBA fork、构建部署、libretro 改造、BIOS、SIO 现状、诊断日志 |
| L2 | [3.2-其他机种.md](handover/3.2-其他机种.md) | GB/GBC 第一版：平台分派、存档/RTC、窗口、BIOS、已知限制 |
| L2 | [3.3-NDS.md](handover/3.3-NDS.md) | NDS（melonDS）：双屏、触摸、分离式+转轴、窗口解锁、Slot-2 GBA、存档/状态、边界 |
| L2 | [3.4-PSP.md](handover/3.4-PSP.md) | PSP（PPSSPP）：核心/资源、OpenGL 渲染、480×272、音频/输入接线、关键坑、边界 |
| L3 | [3.1.1-GBA-联机.md](handover/3.1.1-GBA-联机.md) | 联机协议层：SIO 语义、MULTI 流程、1~4 人、热插拔 |
| L3 | [3.1.2-GBA-单卡下载.md](handover/3.1.2-GBA-单卡下载.md) | multiboot 协议、BIOS 反汇编、测试 ROM、`.bss` 坑 |
| **L4** | [3.1.1.1-联机-本机与局域网.md](handover/3.1.1.1-联机-本机与局域网.md) | 旧 netlink 引擎：TCP 传输层、帧锁步 vs 传输锁步、失败数据 |
| **L4** | [3.1.1.2-联机-锁步移植.md](handover/3.1.1.2-联机-锁步移植.md) | **联机主战场（暂停中）**：mGBA `GBASIOLockstep` 跨进程移植、§3.14 街霸现状 |
| **L4** | [3.1.1.3-联机-自动化测试.md](handover/3.1.1.3-联机-自动化测试.md) | **测试脚本**：画面指纹识别、马车/街霸按键路径、判定标准、踩坑清单 |
| 指南 | [BIOS放置说明.md](handover/BIOS放置说明.md) | GB/GBC/SGB 开机画面 BIOS 放哪、叫什么、CRC 校验、开机画面开关 |
| 会话 | [GB-GBC-handoff-20261126.md](handover/GB-GBC-handoff-20261126.md) | 2026-11-26 上午：GB/GBC 接入、开机画面、音频排查、资产与限制 |
| 会话 | [NDS与设置-20261126-handoff.md](handover/NDS与设置-20261126-handoff.md) | 2026-11-26 晚间：设置选项卡、NDS 接入、分离式窗口/解锁、Slot-2、崩溃与爆音修复 |
| 会话 | [NDS存档与Slot2-20261126-handoff.md](handover/NDS存档与Slot2-20261126-handoff.md) | 2026-11-26 深夜：NDS 电池存档根因（GBK 路径）+ 关窗补写、载入时问 Slot-2、即时存档卡带校验 |
| 会话 | [NDS排帧卡顿-20261126-handoff.md](handover/NDS排帧卡顿-20261126-handoff.md) | 2026-11-26 深夜：手感“95%”实测 = 掉 21% 画面 + 31ms 帧间隔；每帧重绘 + 高精度排帧 |
| 会话 | [NDS音频毛爆-20261126-handoff.md](handover/NDS音频毛爆-20261126-handoff.md) | 2026-11-26 深夜：音频启动欠载回归修复、melonDS 插值、毛爆 A/B 数据与抓取方法 |
| 会话 | [3DS接入-20261126-handoff.md](handover/3DS接入-20261126-handoff.md) | 3DS 第 1 阶段：OpenGL 硬件渲染宿主、机种接线、Azahar 核心 + sysdata；待真 ROM 验收 |
| 会话 | [GBA联机handoff.md](handover/GBA联机handoff.md) | 2026-11-02 联机移植全过程总结（历史） |

## 阅读顺序

1. `0-项目总目标.md`；
2. 你负责的那一层（例如继续联机 → `3.1.1.1`，它顶部写着上级 3.1.1 / 3.1 / 3 的摘要）；
3. 需要背景再往上翻，不要从最深层开始读。

## 联机历史焦点（2026-11-02 20:45，现已暂停）

> 本节是联机工作的历史记录；**联机已按用户要求暂停**（2026-11-26），
> 最新状态与下一步见顶部“2026-11-26 会话交接”和 [3.1.1.2 §3.13/§3.14](handover/3.1.1.2-联机-锁步移植.md)。

**已完成：mGBA 独立版锁步驱动跨进程移植（本机 2 人真实游戏通过）。**
新增核心引擎 `lockstepipc.c`：把 mGBA `GBASIOLockstep` 的相位机
（IDLE/STARTING/STARTED/FINISHING/FINISHED、`attachedMulti/attachedNormal` 裁决、
`addCycles/useCycles`）放进命名共享内存 + 命名事件，每个 RetroTool 进程一个节点，
从而在“每窗口一个进程”的架构下得到 mGBA 单进程多核锁步的等价行为。

- **本机（共享内存）**：马里奥赛车双卡 2P 已通过——两边出现 P1/P2、进入
  GAME SELECT（1P 红 / 2P 绿显示 WAIT），`linktest` 双绿；驱动只挂
  MULTI + NORMAL，不挂 JOYBUS/RCNT（与 mGBA 一致）。
- **局域网（TCP 桥）**：同一引擎带 TCP 镜像层，链路测试双绿、两边逐帧对齐；
  真实游戏（马车）能同步到同一画面，但还停在“连接联机线”页，P1/P2 未出现。
  下一步见 [3.1.1.2](handover/3.1.1.2-联机-锁步移植.md)。

**当前状态（2026-11-12 22:10，第七轮：街霸握手跑通结构性一步）**：

> **新会话从这里开始**：先读 [3.1.1.2 §3.12](handover/3.1.1.2-联机-锁步移植.md)（街霸全过程+根因）
> 和 [3.1.1.3](handover/3.1.1.3-联机-自动化测试.md)（测试脚本），再看下面“下一步计划”。

- **本轮最大进展：找到并修掉街霸握手卡死的根因**（§3.12.9）
  - 根因：锁步引擎在 STARTING/STARTED 把 `SIOMULTI0-3` 清成 `0xFFFF`，而 guest 在 FINISHED
    之前就读这 4 个寄存器 → 永远读到空数据 → 判“没对端”；
  - 修法：母机 STARTING 预载完**立刻**写进 `SIOMULTI`；子机 STARTED 不再清 `FFFF`，直接暴露共享值；
  - 效果：host 的 `SIOMLT_SEND` 从恒 `FEFE` 变成 **`FEFE 3402 CBF9 0000 0001 0002 0001 → 3403 CBF8 → …`**
    （与 mGBA 同构）；`starts` 15 → **60~210**；两边稳定 `am=2 self=2 peer=2`；
  - 仍差：约 60 拍后停住、画面黑屏（没进 VS/选人）。
- **mGBA 对照值已拿到**（本地基准）：`_scratch\mgba-groundtruth\mgba-sf-handshake.log`（12.6 MB，
  DEBUG 级）+ `gba-charselect-1p/2p.png`、`gba-vsmenu.png`。mGBA 的正确答案：
  node0 `FEFE 3427 CBD4 0000 0001 0002 0001`（34xx 递增 / CBDx 递减），node1 `3421 CBDA …`。
- **测试脚本**（先读 [3.1.1.3](handover/3.1.1.3-联机-自动化测试.md)）：
  `tools\gba-link-test.ps1 -Game mk|sf -Runs N`；模板库 `tools\templates\{mk,sf}`；马车 20~23s/轮、街霸 20~21s/轮。
- **街霸要这样跑**（必须带栅栏，否则进不了 MULTI）：
  ```powershell
  $env:RETROTOOL_LS_MODE_BARRIER_MS='120'
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\gba-link-test.ps1 -Game sf -Runs 3 -Atomic 1
  ```
- **当前核心 `cores\mgba_libretro.dll`** = 3,003,423 B，SHA-256
  `4FEEB2B57C5406832F602738C939BB4831712EF9BE4ECEAAFF03DB3D8C7A8226`
  （含：心跳修复 + 原子切换[默认关] + 帧锁[默认关] + JOYBUS dummy + SIOTAP 读写抓包 + **SIOMULTI 发布修复**）；
  同版备份 `cores\mgba_libretro_siofix_20261112_2207.dll`；源码备份 `C:\dev\_backup-siofix-20261112_2207\`；
  上一版 `cores\mgba_libretro_tap3_20261112_2200.dll`（`35E0DFAE…`，无此修复）。
- **修掉会话 30 秒假死**（第二轮）：旧看门狗把“活着但没碰 SIO 的对端”当死节点清掉
  （标题页 36 秒 `att 2→1→0` 断线）。现在 `GBASILFrame` 每帧戳 `lastSeen`；
  标题页停留 2 分钟 `att=2`，准备页不按键存活 90 秒以上（旧核心 36 秒就死）。
- **原子模式切换**（第二轮，默认关）：`sio.c::_switchMode` 前 `modeSwitchHook` +
  `switchGen/switchArrived` 会合；实测 18 次切换 `sw=0`（帧差 3~5 帧，8ms 栅栏等不到）。
- **帧锁 + 同帧提交**（第三轮，默认关）：`RETROTOOL_LS_FRAMELOCK=1` 后帧差从 3~5 帧
  压到 **0~2 帧**，但按 A 成功率没变（4/8 vs 基线 4/6），且 6~14% 的帧撞 47ms 上限。
- **按 A 失败仍是间歇性**（默认配置 4/6 成功）：失败时一边 `self=8`(GPIO)、一边
  `self=2`(MULTI)、`am=1`，副机白屏、主机弹“连接断开”。已排除“时间差/原子性”，
  指向**两边握手状态不同步**（A 键生效帧不同 + MULTI 通路单向近似）。
- **下一步计划（新会话按这个顺序做，详见 3.1.1.2 §3.13）**：
  1. **查“握手跑到 ~60 拍为什么停”**（最高优先）：每秒采样 `starts/fin/to/finishSeq/appliedSeq/ta`，
     判定是漏拍、超时累计、还是游戏主动放弃；把 stall 前后 20 拍 tap 与 mGBA 对照。
  2. **马车回归 10 轮**（`SIOMULTI` 发布修复对马车同样生效，必须确认没变差）。
  3. 街霸若能进 VS/选人：补 `sf\vs`、`sf\char_select` 模板，让脚本能判“成功”。
  4. 之后：4 人、局域网、或联机核同进程（架构备选）。

**2026-11-12 23:00 更新（本次会话，详见 3.1.1.2 §3.14）**：
“约 60 拍后停”的根因已定位：严格模式把 `transferCycles` 翻倍（mGBA 不翻倍），一拍在
guest 眼里变长，guest 在 FINISHED 相位里多写一次 start（**472/1061 次被丢**），对端只看到
隔拍的乱序 token → 身份握手永远不收敛 → 游戏 ~2 秒 / ~590 拍后判失败。
**设 `RETROTOOL_LS_XFER_X2=0` 后 start 丢弃 = 0**，街霸握手真的进入数据阶段、两边到
GAME LINK “Please wait…”；但仍会在 ~1613 拍停（host 先退 MULTI，join SD→0），数据阶段
载荷不同步（host `FCFC` / join `0000`）。新增开关 `RETROTOOL_LS_XFER_X2`（默认 1）和
`RETROTOOL_LS_INCREMENT`（默认 5000），当前核心默认行为不变。下一步：先跑马车 10 轮
回归 `XFER_X2=0`，没变差再改默认。当前核心 3,004,493 B `BA11DCC5…`（含开关）。

> 以下 10-20 / 11-01 的记录是旧 netlink 引擎（`netlink.c`）的历史，仍可对照：

**帧/周期漂移已修到 0**：联机先等 READY 再开第 0 帧、帧锁步 25ms、子机发完 DATA 等帧。
修复后 host/join `mc` 完全相同，马里奥赛车菜单逐像素同帧，2 人 `linktest` 288 次/秒。
真实游戏还剩两道门槛：
1. **JOYBUS 联机检测**：马车菜单用 `RCNT=0xC000` 扫线，我们仍按“无设备”，所以看不到 2P；
2. ~~单卡 MULTI multiboot~~ **已作废**：街霸是多卡 VS，不是单卡（2026-11-12 用户确认）；
   街霸现在卡在模式扫描/多卡握手，见 [3.1.1.3](handover/3.1.1.3-联机-自动化测试.md)。
路线与数据在 [3.1.1.1](handover/3.1.1.1-联机-本机与局域网.md) 第 7 节。

## 状态摘要

| 项 | 状态 |
|---|---|
| 前端（游玩/音频/设置/联机 UI、2~4 开分屏、玩家信息按钮、三色团子图标） | ✅ 稳定；**设置＝总设置 + 17 个机种选项卡**，运行 ROM 时只放开当前机种 |
| **NDS（melonDS 核心）** | ✅ 第一版：双屏 256×384、默认直接进游戏、触摸（鼠标）、即时存档 6.5 MB；**分离式窗口（转轴）**、**窗口解锁**、**Slot-2 GBA 卡（苍月+晓月已识别）**；倒带禁用（状态太大）；游侠修改灰掉（核心不发内存区）；电池存档目录已接通，真实写卡待验 |
| **GB / GBC（同一 mGBA 核心）** | ✅ 第一版：商业 ROM 能跑、存档、RTC、即时存读档；**机型/DMG 调色板/SGB 边框可设**（54 预设）；开机画面需自备 BIOS（[说明](handover/BIOS放置说明.md)）；GB/GBC/GBA 各 113/113 存档倒带回归；个别宝可梦 ROM 的开机阶跃已冻结 |
| 扩展功能（存档/倒带/变速/游侠） | ✅ 已验证；TAS 录制暂缓 |
| GBA SIO（Normal8/32、MULTI 2/4 人、GP、UART） | ✅ 测试 ROM 全绿；JOYBUS 按"无设备即时完成" |
| 单卡下载 | Normal 端到端 ✅；MULTI payload 卡住 |
| **本机真实双卡（lockstep 引擎）** | ✅ 马车 P1/P2、GAME SELECT、**2P 正赛 60fps**；linktest 双绿 |
| **局域网真实双卡（lockstep 引擎）** | ⚠️ linktest 双绿、逐帧对齐；马车同步到连接页但 P1/P2 未出现 |
| 旧 netlink 引擎真实双卡 | ⚠️ 链路层正确；游戏仍不认对端（保留作对照） |

## 2026-11-01 联机进展

- **构建**：`RetroTool.exe` = 247,296 B @07:13:51；`cores\mgba_libretro.dll` =
  2,955,743 B @07:15:22（旧版备份 `mgba_libretro_prev20261101.dll`）。
- **核心改动**：新增 `retro_netlink_service`（只跑握手）；`SyncFrame` 4ms→25ms；
  子机 `localDataSent` 后帧锁步继续等。
- **前端改动**：联机模式先 `StartLinkReadyWait`，双方 READY 后再开第 0 帧。
- **证据**：host/join `mc` 每个采样点完全相同；马里奥赛车标题/主菜单/角色选择逐像素同帧；
  街霸两边同时 `link terminated`（不再一边跑飞）；2 人 `linktest` 288 次/秒。
- **下一步**：JOYBUS 联机检测（马车 2P 入口）、单卡 MULTI multiboot（街霸 GAME LINK）。
- 2026-10-31 的归档包仍保留：`C:\Users\wxj85\Desktop\RetroTool-2026-10-31.zip`
  （源码/前端/构建/文档/核心/配置；不含 `_scratch` 大图和 `saves`）。

## 现场速查

- 项目目录：`C:\Users\wxj85\Desktop\RetroTool`
- 核心：`cores\mgba_libretro.dll` = 3,004,545 B @2026-11-26 18:21（`472DCAC2…`，
  含 `retro_rtc_flush`；联机用的心跳/帧锁/原子切换也都在里头，后两者默认关）；
  备份 `mgba_libretro_gbrtc_20261126_1821.dll`；
  旧回滚基线 `mgba_libretro_working_20261102_2158.dll`；源码 `C:\dev\netlink-full\mgba-netlink`
- 前端：`RetroTool.exe` = 289,792 B @2026-11-26 20:45（`5A192FFE…`，含 GBA/GB 爆音修复 + 崩溃修复 + NDS 分离式/Slot-2）
- NDS：核心 `cores\melonDS_libretro.dll`（3,726,336 B `E173CF78…`）；BIOS/固件 `system\bios7.bin`/`bios9.bin`/`firmware.bin`；
  设置页 NDS 页签；Slot-2 默认不插卡；倒带禁用；细节见 [3.3-NDS](handover/3.3-NDS.md)
- 联机自动化（**先看 [3.1.1.3](handover/3.1.1.3-联机-自动化测试.md)**）：
  `tools\gba-link-test.ps1 -Game mk|sf -Runs N [-Atomic 1] [-FrameLock 1]` 跑 N 轮并给判定/截图；
  底层 `tools\lsvision.ps1`（画面指纹）+ `tools\ls-tpl.ps1`（建模板）+ `tools\templates\{mk,sf}`
- 手工调试：`tools\lsctl.ps1 -Action start|press|shot|screen|status|summary|stop`（双开/按键/截图，不抢焦点）
- 状态日志：`notes\lockstep-<role>-<pid>.txt`（`am/self/peer/starts/to`，**不能当成功判据**）
- 配置：`config\settings.txt`（正常状态 `linkmode=Off` / `linkport=25541` / `bootanim=On` / `gbmodel=Auto` /
  `gbpal=Grayscale` / `sgbborders=On` / `ndsview=Split` / `ndstouch=Touch` / `ndsboot=On` / `ndsgba=`（空）/ `windowfree=Off`）、`config\keys.txt`
- 锁步引擎：`src\gba\sio\lockstepipc.c/.h`；默认 `retrotool_link_engine=lockstep`
- 日志：`RETROTOOL_LS_TRACE=1` 时核心往 stderr 打 `[lspi]`（load/start/finish/wait/frame）；
  旧 netlink 仍写 `notes\link-diag-*.txt` 等
- 历史归档：`_scratch\HANDOFF-archive-2026-10-31.md`

---

## 2026-11-30 第七十四轮：X68000 性能修复（回放快照拖慢主循环）

- 现象：X68000 主窗口长期 ~50fps（目标 55.5），每秒 4~5 次长帧、音频欠载 +9000/s；GBA 同前端 59.7fps 正常。
- 根因：X68000 走轻量回放路径（5 次/秒快照），`Serialize`+`Compress` 同步跑在渲染线程，周期性阻塞主循环。
- 修复（`src/Platform.cs`、`src/MainForm.cs`）：
  - `RewindRate(X68000)` 5/s → 2/s，加入 `RewindStepFrames` 重状态机种；
  - `AddSnapshotLocked` 让 X68000 复用 DC 的可复用缓冲区 + `SerializeInto`，并把 Deflate 移到后台 worker。
- 实测（`tools\bin\PspSoakTest.exe`，已同源重编译）：
  - Human68k 3.02：50.6 → **55.5fps**，longRuns 50/s → **0**，underrun +9000/s → **0**；
  - 悪魔城ドラキュラ HDF：51.6 → **55.5fps**（30 秒 PASS，0 长帧/0 欠载）；
  - 杂志启动盘：50.6 → **55.5fps**。
- 回放功能保留（`snaps 20/10s、rw=On`）。
- 详见 [3.16-X68000-性能修复.md](handover/3.16-X68000-性能修复.md)；证据图 `handover/images/sugoi-*.png`。
- 回滚：`src/MainForm.cs.bak-x68perf`、`src/Platform.cs.bak-x68perf`、`RetroTool.exe.bak-x68perf`（exe 不入库）。
---

## 2026-12-01：PSV Vulkan 前端与 Vita3K 核心调试（交接）

- **Vulkan 前端已打通**：`src\VulkanHost.cs` / `VulkanHost.Readback.cs` / `LibretroCore.cs`，v1 设备协商、`retro_hw_render_interface_vulkan`、DIB 回读、双缓冲；PSV 2×/4× 实测约 59fps，干净退出。默认仍是 OpenGL，`RETROTOOL_VULKAN=1` 才启用。
- **颜色问题定位**：Vulkan 3D 场景过曝/削顶（surface `fmt=43 R8G8B8A8_SRGB`，苹果树取色树干 210/233/146、天空 215/252/252）；原版核心同样如此，非前端/倍率/自编译造成。OpenGL 颜色正确。
- **性能问题定位**：OpenGL 2× 苹果树场景 `process_batches=16.3ms`、`present=0.01ms`，瓶颈在 Vita3K OpenGL 游戏渲染；1× 约 59fps，2× 约 50–55fps。
- **核心编译环境已搭好**：CMake/Ninja/vcpkg/Strawberry Perl/NASM/VS2026；源码 `notes\_dl\vita3k-libretro`，产物 `build\win\bin\vita3k_libretro.dll`；原版备份 `cores\SONY_PLAYSTATION_VITA\core\vita3k_libretro.dll.orig`。
- **核心诊断**：`present-src`、`timing` 日志已加；`VITA3K_DUMP_SURFACE=1` 第 100 帧 dump 成功，第 900 帧（苹果树）因共用 staging 回读崩溃（`0xC0000409`），待改专用 host-visible buffer。
- **仍需做**：修 surface dump → 判断削顶阶段；或 profile `process_batches` 优化 OpenGL 2×；最终回归 1×/2×/4×（OpenGL + Vulkan）。
- 详见 [handover/3.17-PSV-Vulkan与核心调试.md](handover/3.17-PSV-Vulkan与核心调试.md)。

---

## 2026-12-01（第二轮）：PSV Vulkan 画面发白/颜色异常 —— 已定位并修复

- **根因**（推翻了上一条"Vita3K Vulkan 渲染本身过曝"的结论）：**前端创建的 Vulkan 设备缺少核心要求的可选扩展**。
  核心日志：`Vulkan: RetroArch made the device itself, so memory mapping and the optional extensions are off`。
  两个前端 bug：(1) `VulkanHost.SetNegotiation()` 从未被调用，核心的 `create_device`（只登记 v1）拿不到；
  (2) `SET_HW_RENDER`(case 14) 就建了设备，而核心顺序是 14 → 43（交协商接口）→ 41（取接口），设备建早了必用裸设备。
- **修法**（`src\LibretroCore.cs`、`src\VulkanHost.cs`）：case 14 只登记、case 43 把协商接口交给 VulkanHost、
  case 41 先 `EnsureVulkanDevice()` 再给接口；`SetNegotiation` 同时取 v1 `create_device`；`gpu` 参数改用真实 `_gpu`。
- **效果**：设备由核心创建，启用 `uniform_buffer_standard_layout / image_format_list / buffer_device_address /
  external_memory_host / fragment_shader_interlock`；memory mapping `Disabled` → **External Host**；
  3D 场景白纱消失（树场景整幅均值 `(210,240,225)` → `(119,136,125)`），几何/叶片细节恢复。
- **证据**：surface 与 present 逐字节相同（排除呈现拷贝）、surface alpha 全 0（排除 alpha 合成）、
  2D logo 三后端同色（排除全局 gamma）。对比图 `screenshots\psv-vulkan-color\before-after-opengl.png`。
- **残余差异（口味问题，非 bug）**：3D 比 OpenGL 亮一档 sRGB（岩石区域 Vulkan `(121,120,87)` vs `enc(GL)=(120,121,77)`）。
  Vulkan 用 `R8G8B8A8_SRGB` 图像（写入时硬件编码），OpenGL 全程 `GL_RGBA8`；上游 Vulkan 侧更接近真机。
  想让 Vulkan 输出与 OpenGL 一致：`VITA3K_SURFACE_LINEAR=1`。
- **实测**（RTX 5080，External Host）：Vulkan 2×（1440×816）**58.7fps**、4×（2880×1632）**59.6fps**、
  默认 30s **59.6fps**，均 PASS；OpenGL 28s 54.9fps PASS。
- **顺带修**：`RETROTOOL_VITA_RES` / `RETROTOOL_VITA_MEMMAP` 被默认值覆盖（env 先设、默认后设），
  导致 `=4` 实测仍是 2×；现在默认值写入会跳过被 env 指定的项。
- **遗留**：① Vulkan + 窗口截图（`DrawToBitmap` 与渲染线程竞争）约 1/3 运行 `0xC0000409`（原生 C++ 异常，
  改动前就有，不截图 4/4 通过）；② 原版核心 `.orig` + 新前端组合回读失败，发布仍用自编译 DLL；
  ③ Cemu/RPCS3 等其它 Vulkan 核心未回归。
- 详见 [handover/3.18-PSV-Vulkan颜色修复.md](handover/3.18-PSV-Vulkan颜色修复.md)。

### 同轮追加（13:00）：默认仍留 OpenGL，Vulkan 丢设备待修 — 已在 14:40 解决，见下条

- 用户要求把 PSV 默认切 Vulkan、保留更接近真机的颜色。颜色这半已达成，**默认没切**：
  Vulkan 实测约 **1/10 运行丢设备**（`nvlddmkm` id 153 TDR，核心日志
  `vk::Queue::submit: ErrorDeviceLost`，画面冻结）；同批 OpenGL 4/4 通过、0 次 TDR。
- 已排除：前端回读（`RETROTOOL_VULKAN_NOCAPTURE=1` 仍丢）、同步回读（更差，已回退）、
  surface sync 关、内存映射三种模式（external-host 最稳，保留）、单个可选扩展（样本内无显著差异）。
- 核心侧已加兜底：渲染线程主循环 + `libretro_copy_frame_for_presentation` 都 try/catch，
  未捕获异常不再 `0xC0000409`，改为日志 `render thread: frame failed: <what>` 后继续（10/10 不再崩）。
- 下一步：装 Vulkan SDK 开 validation layer / RenderDoc，抓第一条 invalid usage；
  修掉 TDR 再切默认。新增诊断开关：`VITA3K_VK_DISABLE=<扩展名>`、`RETROTOOL_VK_SYNCREAD=1`。

### 同轮收尾（14:40）：丢设备根因已修，PSV 默认已切 Vulkan

- 校验层（免提权从 SDK 安装包里解出 `notes\vksdk\Bin`，21MB）抓到根因：
  **前端 `retro_hw_render_interface_vulkan.handle` 从没赋值（0）**，核心
  `VKState::locked_queue_submit` 的 `lock_queue && handle` 条件不成立 → 渲染线程的
  `vkQueueSubmit` 不加锁，与 `retro_run` 的 submit 并发打同一个 VkQueue
  （`UNASSIGNED-Threading-MultipleThreads-Write`），驱动报 `nvlddmkm` 153 / `ErrorDeviceLost`。
- 同轮另修两条规范违规：`VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO` 43→42（前端常量写错）；
  无 surface 时不再要求 `VK_KHR_swapchain`（核心）。
- 验证：校验层 0 违规（含 GPU-AV）；**15×12s + 2×30s + 3×60s + 6×12s（带间隔）全部 0 崩溃 0 丢帧**
  （修前约 1/3 失败）；残余：背靠背连续拉起短局时约 3/33 次在启动 ~1s 丢一次设备（加间隔 0/6、单会话 60s 0/3），
  丢后画面冻结可重开，不再崩进程。
- 默认 Vulkan 1×/2× **59.6–59.8fps**、4× **59.9fps**，OpenGL 回退 56.1fps；
  真实主程序 28s 存活、画面在动、颜色正常。
- **PSV 默认渲染器已改为 Vulkan**；`RETROTOOL_VULKAN=0` 强制 OpenGL。
- 另：`robustBufferAccess` 默认开启（`VITA3K_NO_ROBUST=1` 关），越界访问不再直接丢上下文。
- 详见 [handover/3.18-PSV-Vulkan颜色修复.md](handover/3.18-PSV-Vulkan颜色修复.md) §11。

### 同轮收尾（15:10）：把"丢设备"本身治掉

- **根因修复后重跑最容易复现的"背靠背连续启动"：12/12、30/30 全部 exit 0，0 次丢设备**（修前约 1/3 失败）。
- 加固：默认启用 **`VK_EXT_robustness2`**（`robustBufferAccess2`+`nullDescriptor`）——Vita3K 的
  uniform/顶点走 BDA，Vulkan 1.0 的 `robustBufferAccess` 管不到 BDA 指针；越界现在返回 0 而不是杀上下文，
  实测无性能损失（59.2fps）。`VITA3K_NO_ROBUST=1` 可关。
- 定位：默认启用 **`VK_EXT_device_fault`**，万一再丢会打 `[device fault] address type=… reported=… precision=…`
  + `vendor code/data`，直接看出是越界读/写还是驱动内部错误（本轮 30/30 未触发，暂无样本）。
- 兜底（实测通过）：连续 3 帧呈现失败 → 核心 `RETRO_ENVIRONMENT_SHUTDOWN` → 前端写
  `notes\device-lost.log`、存档、**用 OpenGL 重启进程重开本作**。踩坑：`Process.Start` 默认继承父进程句柄，
  子进程会卡在 `remove_all: 文件正被另一个进程使用`；改 `UseShellExecute=true` + 3s 启动延迟后正常，
  子进程 `Backend: OpenGL` 且出画面（`screenshots\psv-vulkan-color\recover-b.png`）。
- 验证开关：`VITA3K_FORCE_SHUTDOWN_AFTER=<秒>`（模拟丢设备）、`RETROTOOL_START_DELAY_MS`（重开延迟）。

---

## 2026-12-01（15:55）：PSV × DualSense（PS5 手柄）全功能接入

- **之前已有**：按键按 DualShock 4 布局；`DualSenseHid` 把音频切到手柄内置扬声器（模拟 Vita 喇叭）；
  SDL 触摸板/六轴读取函数都在，但**只喂给 WiiU/GC**——PSV 上触摸只能用鼠标、六轴一帧没喂（Vita 呈失重）。
- **本轮补上**：触摸板 → Vita 前触；按住 L2 → 后触（核心的 rear_modifier）；六轴 → SceMotion（SDL 的 m/s²、rad/s 正好是
  libretro 传感器约定）；手柄没有六轴时给"平放"重力；灯条蓝色（装饰）。
- **顺带修 bug**：前端 `input_state_cb` 对 POINTER 的 index 0..N 全回"按下"，核心据此把同一个指针当成 **8 个手指**
  （鼠标触屏一直如此）。现在 `index > 0` 回未按下，`front=1`。
- **证据**（真 DualSense，USB）：六轴 前端 `-0.34,9.73,1.63` m/s² → 核心 `accel=(0.03,-0.99,-0.17)` g（静止 -1g）；
  前触 `front=1 f0` 横扫 373→611→850→1090；后触 `back=1 b0` 600→838→1077、`buttons=0x100`(L2)；58.5fps 不掉帧。
- **待用户反馈**：六轴轴向未翻转，若某游戏倾斜/陀螺方向反了，改 `FeedPsvMotion()` 一处乘 -1。
- 新诊断：`VITA3K_INPUT_TRACE=1`（核心打 `input:` 行）、`RETROTOOL_PSV_INPUT_LOG=1`（前端 `notes\psv-input.log`）、
  `RETROTOOL_TOUCH_SIM=1/2/3`（合成触摸，验收用）。
- 详见 [handover/3.19-PSV-DualSense全功能.md](handover/3.19-PSV-DualSense全功能.md)。

### 同日（16:5x）：触摸板交互定案 —— 悬停虚影 / 按下接触 / 后触框

用户定的方案，已实现并实测：

- **只悬停不按下** → 画面画圆形虚影（中空圆环 + 中心点），**不向 Vita 发触摸**；
- **按下触摸板** → 才算手指接触屏幕（圆环变实心），按住划动 = 拖动；
- **按住后触修饰键**（默认 L2，`RETROTOOL_PSV_REAR_MOD=L2/R2/L1/R1/L3/R3` 可改）→ 触摸板改映射到
  Vita 背面触摸板，画面显示**半透明框**（Vita 触摸坐标 y∈[108,889]，即画面高度 9.9%–81.7%），
  手指按比例落在框里；非 L2 修饰键时前端替它按 L2（核心只认 L2）。
- 实测（`RETROTOOL_TOUCH_SIM=1/2/3`）：接触 `front=1` 横扫、只悬停 `front=0 back=0`、后触 `back=1 buttons=0x100`；
  证据图 `screenshots\psv-dualsense\touch-hover|contact|rear.png`。
- 兜底：`RETROTOOL_PSV_TOUCH_CONTACT=finger`（手柄不上报触摸板 click 时，用"手指存在"当接触）。
- **等用户回家实测**：①悬停圆环是否跟手 ②后触框位置/大小是否符合手感 ③六轴方向（反了就改 `FeedPsvMotion()` 一处乘 -1）。
- 交接档 §0 就是给这次实测准备的逐项验收表（含"不对时改哪里"）。


---

## 2026-12-01（19:00）：崩溃定位并修复 —— USER 句柄泄漏（"打开设置就崩"）

- **现象**：用户实测 1 分半后点菜单「设置」崩溃；`notes\error.log` 崩前连发
  `Win32Exception: 创建窗口句柄时出错`（堆栈在 `ToolStripDropDown.Show` → `MouseHoverTimer.Start`）；
  WER 记 `BEX64 / ucrtbase.dll / c0000409`；同时 6 条 `LiveKernelEvent 141`（伴生，不是起因）。
- **根因**：进程 **USER 对象以 ~250 个/秒泄漏**，撞到每进程 10000 上限后任何 `CreateWindowEx` 都失败。
  实测：不轮询手柄 +3/14s；轮询在**渲染线程** +3505/14s；同一轮询放 **UI 线程** 60 秒不涨。
  泄漏点是"在渲染线程每帧调 SDL 手柄 API"（SDL 事件/手柄子系统不跨线程安全）。
  **与 DualSense 触摸/六轴改动无关**：11-29、12-01 07:07 的 error.log 已有同样报错。
- **修复**：`PollGamepad()` 默认回到 UI 线程（`_timer.Tick`，内部仍限 120Hz）；
  `RETROTOOL_POLL_EMU=1` 保留渲染线程路径用于复现/回退；新增 USER>8000 时写 `notes\error.log` 告警。
- **验证**：60 秒 USER 43→49→46（原 2441→7444→10000）；20 秒 soak `avg_fps=59.4`、`maxGap=17.2ms`、
  `front=1` 触摸与六轴照常到达核心。
- 详见 [handover/3.20-句柄泄漏崩溃修复.md](handover/3.20-句柄泄漏崩溃修复.md)。

---

## 2026-12-01（19:09）：第二次崩溃 —— 运行中点"专业核心选项"（已修）

- **现象**：游戏运行中打开「系统设置」→ 点「专业核心选项…」→ 崩溃；
  事件日志 19:04:52 `0xc0000409`、`ucrtbase.dll`（偏移与 18:31 那次相同）；
  `notes\error.log` **没有**新记录（3.20 的 USER 句柄泄漏已止住，这是另一个问题）。
- **根因**：`CoreOptionsForm` → `LibretroCore.ProbeCoreOptions()` 会 `LoadLibrary` **同一个核心 DLL**
  并 `retro_init`/`retro_deinit`。该 DLL 正为运行中的游戏加载，Windows 返回同一模块实例，
  于是初始化/销毁直接作用在正在跑的游戏上 → 原生崩溃。
  （`MustProbeInHelperProcess` 早就把 vita3k 列进"必须独立进程探测"，但只有 `PeekSystemInfo` 用了。）
- **复现**：新增钩子 `RETROTOOL_PROBE_AFTER=<秒>`：修复前 `probe start` 后进程退出码 **0xC0000005**；
  修复后 `probe done options=39`（1ms）且存活。
- **修复**：运行中不再加载同一核心——`ProbeCoreOptions` 对"同一个正在运行的核心"直接返回
  运行实例的选项快照（新增 `ActiveInstance`，`Load` 登记 / `Dispose` 清空）；跨"框架型"核心直接返回空；
  对话框读不到选项时给红字提示。验收钩子另加 `RETROTOOL_PROBE_FORM=1`（真的开那个对话框）。
- **验证**：运行中开对话框 `form built` → `form shown` 存活；12 秒 soak `avg_fps=59.1` PASS。
- 详见 [handover/3.21-核心选项崩溃修复.md](handover/3.21-核心选项崩溃修复.md)。

---

## 2026-12-01（19:41）：调试模式（给 AI 截图取证用）

- **开关**：`F4` 随时切；`RETROTOOL_DEBUG=1` 启动即开；`F3` 只开帧率 OSD。
- **画面元素**：①**绿框**=真实游戏画面范围（不在窗口边缘/过小/没有 → 画面异常）；
  ②左上 HUD：**真实秒表**（墙钟，不跟帧率绑定）+ fps + 当前帧 ms + 上一秒最长帧 + 卡顿(>20ms) 计数
  + 窗口/画面矩形/缩放模式 + 平台/核心帧 + 音频状态；③右侧**色卡**（8 彩条 + 8 级灰阶）。
- **落盘**：`notes\debug-state.log`（每 2 秒一行机器可读状态）、`notes\audio-scope.log`（peak/rms/削波）、
  `notes\audio-scope.png`（最近 2 秒波形，dB 刻度；线性刻度下 -35dB 音乐只有 1 像素高）、`notes\debug-mode.log`。
- **音频**：WASAPI loopback 录 Windows 默认输出混音 → 判断"游戏有没有出声"。实测警告页 `-120dBFS heard=False`，
  标题音乐 `peak=-35.9 rms=-47.5 dBFS heard=True` 且波形有内容。
- 证据图：`screenshots\psv-dualsense\debug-hud.png`、`audio-scope.png`。
- 详见 [handover/3.22-调试模式.md](handover/3.22-调试模式.md)。

---

## 2026-12-01（19:50）：调试模式写进总则 + 自测"调试模式不是卡顿源"

- **总则更新**：`handover\0-项目总目标.md` 交接规则新增第 8 条，并新增 **§6 验收方式（所有会话统一）**：
  任何截图/性能/音频/画面验收都必须开调试模式（`RETROTOOL_DEBUG=1` 或 F4），截图必须含**绿框 + 左上 HUD + 右侧色卡**，
  没有调试模式的截图不算验收证据；判读顺序、落盘文件、自动化截图命令、验收钩子不得写用户设置，都写进 §6。
- **苹果树卡顿量化**（PSV/Vita3K/Vulkan，988×585，90 秒，每 2 秒采 max）：
  - 不开叠加（`RETROTOOL_FPS_LOG=1`）：max 15–20ms，最高 19.7ms，卡顿计数仅启动阶段 +4 → **完全不卡**；
  - 旧调试模式（UI 线程每 60ms 编码波形 PNG）：max 34–37ms、卡顿 22–31 → **调试模式自己造成卡顿**；
  - 修好后（O(1) 统计 + 线程池每 2 秒写 PNG）：90 秒内仅 2 次 35–39ms、卡顿 +2 → 开销可忽略。
- 教训：**取证工具本身不能改变被测对象**。以后加任何 HUD/日志都要用 `RETROTOOL_FPS_LOG=1` 对照一次。
---

## 2026-12-01（22:05）：4K 最大化掉帧已修 —— 根因是 WinForms 双缓冲（不是 GPU/呈现）

- **现象**：PSV/Vita3K（Gravity Rush）窗口最大化（4K/300%，客户区 3840×1949 = 7.48Mpx）后
  fps 从 60 掉到 ~47–50；核心/拷贝/位块/绘制四块加起来只有 ~13ms，却 20ms 一帧。
- **根因**：`MainForm` 构造里的 `DoubleBuffered = true`。WinForms 每帧把整窗后备位图
  （≈30MB）BitBlt 一次到窗口，这步在 `OnPaint` **之外**，所以四块仪表永远看不到它 ——
  正是前几轮找不到的那 **11–12ms**。**GDI 前端本身够 4K 60fps**。
- **修法**：新增 `UpdateDoubleBufferingPolicy()`——**只对"单屏 GDI 位块 + 无整窗 GDI+ 叠加"的帧关双缓冲**
  （客户区 > 1.5Mpx 才关；小窗口保留防闪烁），`RETROTOOL_DBUF=on|off` 可强制；
  `rate.log` 每行加 `dbuf/bg/core/copy/blit/paint`。
- **实测（`notes\rate.log` 的 `paints_delta`，同机同场景）**：
  dbuf on **50.1/s** → dbuf off **60.6/s**；PSV 4K 最大化最终版 **60.72/s**（min 60）；
  真实 `RetroTool.exe` + `SW_MAXIMIZE` **60.75/s**（min 60）；默认窗口 3026×1769 **60.55/s**；
  小窗口 1004×621 仍开双缓冲 **60.0/s**。
- **NDS 必须例外**：NDS 双屏/3DS 走 `g.DrawImage`（GDI+），4K 最大化直画要 **47.8ms/帧（21fps）**，
  留双缓冲才 **6.9ms/帧（41–42fps，= 改前水平）** → 这些路径继续双缓冲，是本轮实测出来的边界。
- **作废**：3.22 里"4K 满帧必须换 D3D11/DXGI flip 或 Vulkan 呈现"的结论撤销；D3D9 保留 opt-in 参考。

- **顺带修**：`RETROTOOL_WIN` 钩子会把用户的 `scale` 写成 Integer（退出时写回钩子值）→ 现在记录钩子前值。
- **测量手法修正**：`PspSoakTest` 以前没 DPI manifest（窗口只有 1280×649，测不到 4K）；
  现带 PerMonitorV2 manifest + 墙钟看门狗（`--maximize-at` / `--screen-shot-at`）+ `CopyFromScreen` 取证 + 结束 `Environment.Exit`。
- **遗留**：NDS/3DS 在 4K 最大化仍 41–42fps（GDI+ `DrawImage` 缩放），修法是把双屏绘制换成
  帧缓冲子矩形的 GDI `StretchDIBits`（未做、未验证）。
- 证据：`screenshots\psv-4k-dbuf\client-4k-fit.png` 等；原始数据 `notes\4k-dbuf\`；
  备份 `RetroTool.exe.bak-dbuf4k` / `src\MainForm.cs.bak-dbuf4k`；回退 `set RETROTOOL_DBUF=on`。
- 详见 [handover/3.22-调试模式.md](handover/3.22-调试模式.md) §"2026-12-01（22:05）"。
---

## 2026-12-01（22:40）：闪白 / 调试 HUD 抢图层 / 加载提示条闪烁 —— 已修（自绘缓冲 PaintBuffer）

- **现象**：①关双缓冲后画面不拖不碰也闪白；②调试模式信息栏/绿框像和画面"抢图层"；③加载 PSV ROM 时右上角提示条闪。
- **根因**：都是"直画窗口"的中间态被 DWM 抓到：
  ① `OnPaintBackground` 每帧用主题色（`SystemColors.Control`=**240**）刷整窗 → 闪白（实测 6.7% 采样打到 240）；
  ② 画面是一次 `StretchDIBits`、叠加是一批 GDI+ 调用，两批操作谁先落地不保证 → 抢图层
  （HUD 区域亮度 8.0~198.6 乱跳）。
- **修法**：新增 `src\PaintBuffer.cs`（内存 DC + 32bpp DIB，整帧画完**一次 `BitBlt`** 提交，4K 约 2–3ms）；
  `UsePaintBackBuffer()` 决定"直画（无叠加，最快）"还是"走缓冲（原子）"；跑游戏时不再让 WinForms 擦背景。
  两个关键坑：提交前必须 `Graphics.Flush()`+`GdiFlush()`；GDI+ 背景填充会**在 BitBlt 之后**落地。
- **实测**：PSV 4K 最大化 **60.56**（直画）/ **59.17**（+调试叠加，缓冲；改前 44.8）；
  小窗口 1004×621 + 叠加 **60.50**；**NDS 4K 最大化 60.22**（改前 41–42，顺带解决）；
  提示条注入测试 `rate.log`：`mode=direct → buf（提示条 12 秒）→ direct`。
- **测量工具**：新增 `tools\FlickerProbe.cs`（从窗口 DC BitBlt，4000–8000 次/秒；`CopyFromScreen` 被锁在 60/s、
  与闪烁同频会漏采）。**注意**：我第一次用了 `CAPTUREBLT`，那个标志本身就是"连光标一起闪"的来源，
  用户报的"鼠标光标闪烁"是我的测量工具造成的，已去掉（现在只 `SRCCOPY`）。
- 回退：`set RETROTOOL_PAINTBUF=0`；备份 `RetroTool.exe.bak-dbuf4k` 等。
- 详见 [handover/3.22-调试模式.md](handover/3.22-调试模式.md) §"2026-12-01（22:40）"。
---

## 2026-12-01（22:56）：快捷键撞车微软拼音 → 显示帧率改为 Ctrl+Shift+O

- **现象**：用户输入法突然输出繁体字。
- **根因**：`Ctrl+Shift+F` 同时是我们的"显示帧率"热键和微软拼音的"简/繁切换"全局热键；
  在应用里按一次会把用户的 `Output charset` 从 0(简) 翻成 1(繁)（`HKCU\Software\Microsoft\InputMethod\Settings\CHS`）。
- **处理**：注册表已改回 0（简体）；代码里热键改为 **Ctrl+Shift+O**，菜单项加 `Ctrl+Shift+O`/`Ctrl+Shift+D` 提示。
- **教训**：自定义快捷键必须避开系统/输入法全局热键（Ctrl+Shift+F / Shift+Space / Ctrl+. / Ctrl+Space）。
- 另：PSV"右摇杆无效"经用户确认是**游戏前期不支持转动视角**，非 bug；顺手加了摇杆诊断
  （`rate.log` 的 `aqL/aqR/rx/ry`、`pad-trace.log` 的 `RX/RY`）。
- 详见 [handover/3.22-调试模式.md](handover/3.22-调试模式.md) §"2026-12-01（22:56）"。
---

## 2026-12-01（23:20）：手柄输入延迟实测 + 采样滞回 9.9ms → 0.1ms

- **分段实测**（全部有工具/日志可复核）：手柄→PC **2.0ms**（DualSense 有线 250Hz、报告间隔 4.00ms，`tools\bin\HidRateProbe.exe`）；
  前端采样滞回 `padAge` 改前 **avg 9.9 / max 26.2ms** → 改后 **0.1 / 0.1ms**；出帧→绘制 `f2p` 0.2ms；
  4K 绘制 2–3ms；音频缓冲 16–20ms；显示合成 ≈16.7ms。**到屏幕合计 ≈22–39ms**。
- **根因**：输入轮询用 WinForms Timer，`WM_TIMER` 是最低优先级消息，UI 线程一直画帧就把 tick 饿死
  （Interval 改 4ms 实测仍只有 65 次/秒）；且轮询与 60Hz 帧相位不同步，平均等半帧、最坏 26ms。
- **改法**：① 线程池定时器每 4ms 往 UI 线程 Post 轮询（57→181 次/秒，单次仅 0.11ms）；
  ② 渲染线程跑帧前 `RequestFreshPad(2)` 同步要一次新鲜采样（强制绕过限流；1732 次仅 1 次超时）；
  ③ `timeBeginPeriod(1)`。4K 帧率 60.5 无退化。
- **新诊断**：`rate.log` 加 `padAge/f2p/freshTo/padPoll/pollMs/audioQ`；`PspSoakTest --latency-*` 端到端探针。
- **回退**：`set RETROTOOL_LEGACY_POLL=1`。
- 详见 [handover/3.22-调试模式.md](handover/3.22-调试模式.md) §"2026-12-01（23:20）"。
---

## 2026-12-01（23:35）：PSV 即时存档=核心不支持（硬结论）；无线手柄第一步（传输方式检测）已完成

- **PSV 即时存档/倒带**：核心里是空实现（`libretro_vita3k.cpp:4126` → `retro_serialize_size(){return 0;}`
  注释 `Save states not supported`），官方文档同一结论（docs.libretro.com/library/vita3k/ States ✗）。
  前端已有保护（PSV 不进 `SupportsRewind`、size=0 时 `Serialize()` 返回 null），现在不会崩只是灰着。
  真要做需要核心级序列化：①内存映射 ②CPU/JIT 上下文 ③内核对象 ④GPU 状态（极高难度），按上游经验是月级工程。
  已给出三条路线：A 核心里做序列化（先做只读快照可行性探针）／B 进程级挂起恢复（一周内、但不支持存档到磁盘/倒带）／C 等上游。
- **无线手柄（本轮已做）**：新增 `src\GamepadTransport.cs` 检测 USB/蓝牙（HID 路径含 `00001124` 判为蓝牙）；
  `PrepareControllerAudio()` 蓝牙下跳过 USB 专用 HID 音频报告（0x02）并写日志说明；
  `notes\pad-trace.log` 每 5 秒记 `连接=`；`tools\bin\HidRateProbe.exe` 打印连接方式+报告率（有线实测 250 次/秒、4.00ms）。
- 无线下还需用户实测：蓝牙配对后跑 `tools\bin\HidRateProbe.exe 3` 与一局游戏，看 `pad-trace.log` 的连接/
  按键/摇杆/触摸，以及 `controller-audio.log` 的跳过说明；蓝牙音频端点延迟更大，建议声画要求高时改回系统输出。
- 详见 [handover/3.22-调试模式.md](handover/3.22-调试模式.md) §"2026-12-01（23:35）"。
---

## 2026-12-01（23:40）：蓝牙 DualSense 触摸板/六轴失效 → 根因是"兼容报告"，读 feature 0x05 解决

- **现象**：切蓝牙后按键/摇杆正常，PSV 下**触摸板、六轴失效**。
- **根因**：DualSense 蓝牙下默认只发 `0x01` **兼容报告**（触摸/六轴字段全 0），
  主机读一次 **feature report `0x05`** 后才会切到 `0x31` **扩展报告**。
  原始 HID 报告证据（`tools\bin\DualSenseRawDump.exe`）：切换前 `id=0x01 ... 00 00`，切换后 `id=0x31 ... 六轴数据`；
  SDL 能力同步从 `touchpads=0 accel=0 gyro=0` 变成 `touchpads=1 fingers=2 accel=1 gyro=1`。
- **修法**：`DualSenseHid.WakeExtendedMode()`（枚举 Sony HID → `HidD_GetFeature(0x05)`），首次轮询前调用一次，
  日志 `notes\controller-wake.log`；`pad-trace.log` 每 5 秒带 `caps[...]`。
- **蓝牙实测**：报告率 **600 次/秒、间隔中位 1.26ms**（有线 250 次/秒、4ms），偶发 26ms 长间隔；
  **Windows 蓝牙下不暴露 DualSense 音频/麦克风端点** → 音频回退系统默认输出，"切内置扬声器"是 USB 专用（蓝牙已跳过并记日志）。
- 详见 [handover/3.22-调试模式.md](handover/3.22-调试模式.md) §"2026-12-01（23:40）"。
---

## 2026-12-01（23:45）：PSV 系统对话框点不到 → 核心 overlay 触摸通路没接（核心补丁已编好部署）

- **现象**：游戏内鼠标触摸正常；Vita3K 自己的系统对话框（读档/存档确认 OK/取消）点不动。
- **根因**：overlay 的按键通路 libretro 版接了（`poll_overlay_input` 有 `BUILD_LIBRETRO` 分支），
  但**触摸通路**读的是 `emuenv.ctrl.overlay_mouse`，只有独立版 SDL 前端会写 → libretro 版永远是 (0,0,false)。
- **补丁**：`libretro_input.cpp` 里把 `RETRO_DEVICE_POINTER` 换算成 960×544 虚拟视口写进 `overlay_mouse`
  （含按下状态）；重编核心并部署到 `cores\SONY_PLAYSTATION_VITA\core\vita3k_libretro.dll`。
- **回滚**：同目录 `vita3k_libretro.dll.bak-overlay-touch`；源码 `.bak-overlay-touch`。
- **待验收**：在真实读档确认框上用鼠标/触摸板点 OK（用户执行）。冒烟 26 秒 PASS、画面正常。
- 详见 [handover/3.22-调试模式.md](handover/3.22-调试模式.md) §"2026-12-01（23:45）"。

---

## 2026-12-02（00:40）：DualSense 蓝牙音频打通（手柄扬声器可当输出用）+ 当日收尾计划

- **结论**：蓝牙下 PC 能直接推手柄扬声器。音频**不走蓝牙音频 profile**，而是塞在 HID 输出报告
  `0x36`（398 字节）里：3kHz 触觉线圈 + 一帧 10ms Opus（CELT-only，CBR 160kbps）+ CRC-32（种子 `0xA2`）。
- **两个坑**：① Opus 必须 CELT-only，否则只有一声功放 pop（实测）；② 状态块必须显式把通路切到
  内置扬声器并给音量（手柄默认通路是"耳机"、音量可能 0）。
- **音质**：编码前做 180Hz 高通 + tanh 软限幅、扬声器音量降到 75% → 用户实测"爆音好了很多很多"。
- **集成**：`src\DualSenseAudio.cs` + `LibretroCore.OnAudioBatch` 挂钩 + 菜单「输出到手柄扬声器」+
  设置项 `padspeaker`；独立工具 `PadSpeakerTest.exe`、`PadMusicPlay.exe`（FLAC/MP3/WAV 直接放）。
- **验收**：PSV 35 秒 59.7fps、1869 个报告/0 失败；用户确认有声音且延迟低于电视→BOSE 音响。
- 详见 [handover/3.24-DualSense蓝牙音频.md](handover/3.24-DualSense蓝牙音频.md)。

---

## 2026-12-02（07:05）：手柄电量显示 ✅ + 手柄麦克风（链路通，响度待验）

- **电量**：蓝牙 `buf[54]` / 有线 `buf[53]`（`status[3]`，低 4 位电量档、高 4 位充电状态）；
  右上角角标「手柄 95%」+ 菜单开关（`padbattery`）+ 低电量提醒（≤20%，`RETROTOOL_PAD_BATTERY_LOW` 可覆盖阈值）。
- **麦克风**：`0x32` 开麦 + `0x31` 音频变体 Opus 解码 + 前端 `MicSource.DualSense` + 核心 `SceAudioIn` 桥接。
  **实测扬声器与麦克风在蓝牙下互斥**（`0x36` 流一开，麦克风只剩 3–19 包/16 秒），
  已实现"开麦自动关扬声器、关麦恢复"。
- 详见 [handover/3.25-DualSense麦克风.md](handover/3.25-DualSense麦克风.md)。

---

## 2026-12-02（07:20）：PSV 即时存档可行性 —— 已量到快照体积

- 核心无任何状态序列化机制（`retro_serialize_size()` 直接 return 0）。
- 4 GiB 只是地址空间；**实测已提交页只有 534.8–535.0 MB**（位图 3677 MB 是预留，不是要写盘的量）。
- 结论：单次快照 ≈ 550–600 MB（1–2 秒写盘）**可行**；倒带需要脏页增量（Vita3K 有页保护机制可做抓手）。
- 探针：核心 `RETROTOOL_MEM_PROBE=1` → `notes\core.log` 里的 `memprobe:` 行。
- 详见 [handover/3.26-PSV即时存档可行性.md](handover/3.26-PSV即时存档可行性.md)。

---

## 2026-12-02（12:15）：PSV 即时存档 —— 保存可用（57.9MB/119ms），恢复不可用（缺暂停）

- 状态格式 v3：页清单 + 非零页位图 + 27 个 guest 线程 CPU 上下文；**保存 119 ms / 57.9 MB**。
- **恢复在运行期必然死锁**（写页/恢复上下文与 guest 线程竞争），`VirtualProtect` 规避也无效；
  根因是缺"所有 guest 线程静止"的暂停闸门。
- 已默认对用户隐藏（前端仍显示"当前核心不支持即时存档"），开发者可用 `psvstateexperiment=On` 打开实验。
- 倒带可行性标定已完成：重力眩晕 10 秒窗口 30–37 MB，判定"可用"。
- 详见 [handover/3.26-PSV即时存档可行性.md](handover/3.26-PSV即时存档可行性.md)。

---

## 2026-12-02（17:20）：PSV 即时存档 —— 保存跑通（1.07s / 32–58MB），恢复会卡死或崩（缺内核对象）

- `retro_serialize` 放进 `kernel.pause_threads()` 保护：保存不再卡住，实测 total **1.07 s**（等线程 1 s + 拷贝 70 ms）。
- 恢复写页改成"按 VirtualAlloc 区域批量改保护 + 内容相同跳过"：**17,932 ms → ~40 ms**；`retro_unserialize` 不再因
  "status 等不满"误判中止（`holds.pause` 不体现在 status 上）。
- 但恢复后**画面冻结**（guest 内存变化从 500–800 页/2s 掉到 5 页/2s）；另一次直接 `UNKNOWN_THREAD_ID` /
  `UNKNOWN_LW_MUTEX_ID` / `UNKNOWN_COND_ID` + `0xC0000005` **崩溃**。
- 根因已验证：快照只有 guest RAM + CPU 上下文，**Vita3K 的内核对象（线程/信号量/互斥/条件变量/事件/句柄）在
  host 内存，不在快照里** → 恢复后等待中的线程永不醒、从内核返回的 ID 已失效。下一步是内核对象快照。
- 实验默认仍关闭（`psvstateexperiment=Off`）；保存路径本身可用，可作为将来"只存档/倒带"的基础。
- 详见 [handover/3.26-PSV即时存档可行性.md](handover/3.26-PSV即时存档可行性.md)。

---

## 2026-12-02（19:40）：PSV 即时存档恢复第二轮 —— 不再崩进程，但只有约一半成功

- **新增内核状态探针**（`RETROTOOL_KSTATE=1`）：dump 每个 guest 线程的
  `id/name/status/waitType/waitId/pc/exitStatus`，并和存档时逐 id 对比。冻结从此有客观判据：
  成功 `same=全部`，失败 `statusChanged=2`（随后画面冻结）。
- **新增快测靶子 VitaPong**（6.7 MB 状态、3 线程、恢复 5 ms、持续动画），比重力眩晕快两个数量级；
  进游戏 `--click "4:1473:803"`，球位用 `_scratch\ballpos.py` 精确提取判读。
- **修掉两个缺陷**：① 不对"正在内核等待"的线程写寄存器（会从错误 host 栈帧返回）；
  ② 恢复时跳过所有 guest 线程栈 / TLS 页（重力眩晕 1072 页）。→ 由"必然冻结/崩溃"变成"不崩、约一半可用"。
- **成功时的正确性证据**：VitaPong 读档后连续 4 秒的球轨迹与存档点之后 4 秒逐秒吻合（像素级坐标一致）。
- **重力眩晕仍不可用**：恢复 1037 ms 成功返回，但约 10 ms 后进程死亡。
- **根因（本轮新查明）**：失败时 guest 内存 `changed=0`（主线程在空转）、显示队列线程 `dormant`；
  `emuenv.gxm.display_queue` / `SceGxmSyncObject` 时间戳 / `notification_region` 都是 **host 结构**，
  不在 guest 内存里，回滚 guest RAM 反而让它们和 guest 侧对不上。
- 试过"`ThreadState::wait()` 醒来先过暂停闸门"：**3/6，与基线无差别 → 已回退**（负结果）。
- 下一步建议：先给 **GXM 显示队列 + 同步对象**做快照（比"全内核对象"小得多、收益最直接）。
- 实验默认仍关闭；核心源码不在 git（`notes/` 被 ignore），改动已导出为
  `handover\patches\2026-12-02-psv-state-restore.diff` + `C:\dev\_backup-psv-state-20261202_1940\`。
- 详见 [handover/3.26-PSV即时存档可行性.md](handover/3.26-PSV即时存档可行性.md)（§19:40 节）。

---

## 2026-12-02（20:25）：PSV 即时存档 —— **VitaPong 上真的可用了（6/6）**，根因是 GPU 页被回滚

- **根因（已实测确认）**：读档时把 **GPU/渲染状态**也回滚了——GPU 内存 `gpu_mem`、着色器微码
  `fragment_usse`、`sceGxmSyncObject`、显示队列 entry。实测 VitaPong 一次读档回滚 278 页，
  其中 **约 196 页是 GPU/显示管线**，只有约 82 页是游戏自己的（`Newlib heap` + 代码段）。
  宿主侧的渲染器/显示线程永远是"现在"的，回滚这些页 → guest 与渲染器对不上 → 主线程空转、冻结。
- **修法：选择性恢复** —— 按分配名字排除设备/渲染页，默认 `gpu_mem, fragment_usse, sceGxm`。
  `alloc()` 的名字映射需要 `PAGE_NAME_TRACKING`，已在 Release 打开；该表为空时**即时存档自动对外关闭**。
- **实测（VitaPong，存档 t=12 / 读档 t=20）**：成功率 **6/6**；读档 5–8 ms；
  读档后 1 秒 3 个线程全存活；标定 `changed=101–123 页/样本`（与读档前同量级）。
- **画面对齐证据**：读档后连续 4 秒的球心坐标与存档点之后 4 秒**逐秒吻合**
  （t=22≡t=14、t=23≡t=15 完全相同）。
- **重力眩晕仍不可用**：从"10 ms 就死"变成"0.8 s 后 `0xC0000005`"；
  `keptByName` 只有 31 页（它的 gpu_mem 在存档时大多未提交，不在页清单里），
  剩下卡在 `avPlayer` 四线程 / `MovieAudioThread` / soloud 的宿主状态上。下一步做音视频宿主状态快照。
- 实验默认仍关闭（`psvstateexperiment=Off`）；默认路径回归 20 秒 `59.4 fps PASS`。
- 备份：`C:\dev\_backup-psv-state-20261202_2040\`（cpp + mem.cpp + dll + settings + 文档）；
  补丁：`handover\patches\2026-12-02-psv-state-restore.diff`（598+/98−）。
- 详见 [handover/3.26-PSV即时存档可行性.md](handover/3.26-PSV即时存档可行性.md)（§20:25 节）。

---

## 2026-12-02（20:40）：PSV 即时存档方案讨论 —— GPU 对齐三步走 + VM 路线查证（未开工）

- **定稿路线：把"设备状态"改成"重建"而不是"恢复"**，三步：
  1. 存档前 `vkDeviceWaitIdle` + 刷干显示队列（消灭 in-flight）；
  2. 读档后**重建**渲染器缓存，取代现在"不回滚 GPU 页"的绕过；
  3. 读档后**补齐 fence**（对每个 `SceGxmSyncObject` 触发一次完成信号）。
  工程上有现成名字：**设备丢失恢复（TDR 恢复）**——销毁全部 GPU 对象、重建、继续，只是黑一两帧。
- **VM 快照路线已查证，作为备选**：硬件直通必须开不了检查点；virgl/Venus「Snapshots: Not
  possible」；能快照的只有纯软件 Vulkan（lavapipe）→ 3D 游戏个位数帧。
  两者撞在同一定律：**设备状态不能恢复，只能重建**。
- **待定问题清单（见 3.26 §D）**，其中最关键的一条：**存档是否要求"关掉 RetroTool 再开也能
  读回来"**。现在能工作的前提是那些阻塞线程的宿主栈还在同一进程里；要跨启动就得像 RPCS3 那样
  重放 syscall（`syscall_args[8]` + `loaded_from_savestate`），工作量差一个量级。
- 详见 [handover/3.26-PSV即时存档可行性.md](handover/3.26-PSV即时存档可行性.md)（§20:40 节）。

---

## 2026-12-02（21:05）：PSV 即时存档 —— 定了三期交付顺序（用户决定）

| 阶段 | 目标 |
|---|---|
| **1** | 不关游戏就能读档成功（同会话，目标是**真实游戏**而不只是 VitaPong）|
| **2** | 关掉 RetroTool（不关机）也能读档成功 |
| **3** | 关机重启后也能读档成功 |

- 阶段 2 与 3 技术上几乎是同一件事（都是跨进程重建），台阶在 1→2，2→3 几乎免费。
- quiesce 不做单独实验，但它必然是**阶段 2 的第一步**（那时宿主栈已不存在，只有 quiesce 或 syscall 重放两条路）。
- 阶段 1 任务顺序：① 修掉重力眩晕读档后 0.8 秒的 access violation（`p1=0x4000F88A2`，
  疑似 guest 地址 `0x000F88A2` 落在未提交页）；② 存档前 device idle；③ 读档后重建渲染器缓存；
  ④ 超时兜底 + 自检判据（N+1 期望值）。
- 估算口径改成"AI 实际耗时"（一个"今晚"=4–5 小时），见 3.26 §E。
- 详见 [handover/3.26-PSV即时存档可行性.md](handover/3.26-PSV即时存档可行性.md)（§F 节）。

---

## 2026-12-03（10:05）：PSV 读档复测 —— 画面异常/BGM 修复**未生效**（3 轮存读 + 对照）

- 当前 DLL（07:56:58）：`Sgx` keep 生效（`Sgx Buffer Allocator Memory kept=97`）、`files=2/2` 生效，
  但读档后 **2–12 秒 guest 在 PC `0x81155bf6` 野指针崩溃**（`0xC0000005`，地址 `0x37B23146`/`0x3E880000`），
  真实窗口先错位条纹后黑屏；`rms` 从 48 掉到 **0** 并保持 → BGM 仍消失。
- 对照（不存不读 140 秒）：0 崩溃、0 invalid、`rms` 13–49、PASS → 崩溃由存/读引入。
- 判读陷阱：`DrawToBitmap` 读档后会冻结/白屏（假象），验收必须用 `CopyFromScreen` 桌面截图。
- 下一步：按 §08:00 重建 GXM patcher/program（或移出 guest 内存）；音频需快照/重建 sndx+avPlayer；
  根因修复前 `psvstateexperiment` 应保持 Off（当前是 On）。
- 详见 [handover/3.26-PSV即时存档可行性.md](handover/3.26-PSV即时存档可行性.md)（§2026-12-03 10:05 节）。
