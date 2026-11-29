# 【会话交接】前端大改（设置选项卡）+ NDS 接入 + 崩溃/爆音修复（2026-11-26 晚）

> **项目总目标（必读）**：RetroTool = 像真机一样的 GBA/多机种模拟器 + 方便游玩/TAS/改 ROM 的工具；
> 验收以真机/参考实现（mGBA / melonDS）为基准，游戏只作验收用例。详见 [0-项目总目标.md](0-项目总目标.md)。
>
> **本文性质**：2026-11-26 **晚间**这一次会话的交接总结（上午的 GB/GBC 接入见
> [GB-GBC-handoff-20261126.md](GB-GBC-handoff-20261126.md)）。正式分层文档仍是
> [1-前端与框架](1-前端与框架.md)、[3.2 其他机种](3.2-其他机种.md)、[3.3 NDS](3.3-NDS.md)。
>
> **结论先行**：设置改成“总设置 + 17 个机种选项卡”（运行 ROM 时只放开当前机种）；
> **NDS 已接入**（melonDS 第二核心，双屏/触摸/即时存档，分离式窗口+转轴、窗口解锁、Slot-2 GBA 联动都可用）；
> 修掉两个真问题：**“空窗口打开 ROM 软件消失”**（mGBA 空载查内存空指针）和 **GBA/GB 爆音**
> （GB 的 5ms 平滑被无差别套到所有机种）；GB/GBA/NDS 回归全绿。**GB 的最新听感还等用户确认**。

## 1. 本次会话目标（按用户提出顺序）

1. 菜单细化：一个总菜单 + 按机种选项卡；运行 ROM 时只有对应机种可选，未载入 ROM 全可调；
2. 完善 GB 模拟，然后添加 NDS 模拟器；
3. NDS 分离式窗口（按真机两屏间距，中间画转轴）；设置里加“窗口解锁”（自由拖动/缩放）；
4. NDS↔GBA 联动（苍月的十字架读到晓月圆舞曲给游戏内奖励）；
5. 修“打开 RetroTool 载入恶魔城 ROM，软件消失”；
6. 修 GBA 爆音（随后发现 GB 也被同一逻辑影响）。

## 2. 做了什么（每项都带可检验证据）

### 2.1 设置改版：总设置 + 机种选项卡

- `SystemSettingsForm` 改成 `TabControl`：第 1 页 **总设置**，后面按 `src\PlatformRegistry.cs` 出 17 个机种页
  （MSX/X68000/FC-NES/SFC-SNES/MD/PCE-CD/SS/PS/GB-C/GBA/NDS/PSP/3DS/PSV/NeoGeo/NGP-C/WS-C），共 18 页；
- 锁定三层：`Selecting` 取消 + `SelectedIndexChanged` 兜底（程序改索引不触发 Selecting）+ 非当前页控件禁用；
  底部提示条写明“正在运行 X：只能修改本机种…”；
- 已接入页：GB/C（机型/调色板/SGB 边框/BIOS 状态）、GBA（开机画面+入口说明）、NDS（见 2.3–2.6）；
- 证据：`tools\bin\SettingsTabsTest.exe` **38 项全过**（含真实 `WM_LBUTTONDOWN` 点被锁页仍停在当前页）；
  截图 `_scratch\gbpal\tabs-gb6.png`（载 GB）、`tabs-nds2.png`（载 NDS）、`tabs-general.png`（未载入）。

### 2.2 GB 补齐

- GB/C 页显示 **BIOS 状态**（`gb_bios.bin`/`gbc_bios.bin`/`sgb_bios.bin` 有/无）；
- 按键新增 **X / Y**（libretro 9 / 1，默认 U / I，`config\keys.txt` 可改）；
- **5 分钟浸泡**（Wario Land 1）：工作集 53~66 MB（无上涨）、句柄 425~433、干净退出、`.sav` 8192 B；
  `_scratch\gb-soak\gb5min.csv`；
- 存档/倒带回归 GB **113/113**；MBC 10 种矩阵、RTC 跨运行落盘等见 [3.2 §3.3](3.2-其他机种.md)。

### 2.3 NDS 接入（melonDS，第二个核心）

- 核心：`cores\melonDS_libretro.dll` = **3,726,336 B**，SHA-256 `E173CF78…`
  （melonDS 0.9.3；libretro buildbot nightly 2026-11-25，zip `AD9EBD26…`）；
- BIOS/固件（用户自备 dump）：`system\bios7.bin` 16,388 / `bios9.bin` 32,768 / `firmware.bin` 262,144；
  缺了用 FreeBIOS；melonDS 会改写 `firmware.bin` 并留 `.bak`；
- `.nds/.ids/.dsi` → `RetroPlatform.NDS`；`ResolveCorePath` 按平台选核心，NDS 找不到就报缺核心（不回退 mGBA）；
  `EnsureCore(platform, saveDir)`：同 dll 只切 Platform，换机种/换 NDS 游戏才重建核心；
- 双屏 `av=256x384`，窗口 2:3；默认 `melonds_boot_directly=enabled` **直接进游戏**；
- 触摸：`DEVICE_POINTER(6)`，鼠标按画面实际矩形归一化到 -32767..32767，melonDS 自己映射到下屏；
  默认 `touch_mode=Touch`（Mouse 模式读不到指针）；实测点“剧情模式”进过场；
- 存档目录：melonDS 在 `retro_init` 就缓存 `GET_SAVE_DIRECTORY`，因此核心创建时就指向
  `saves\Native\NDS\<游戏>\`（`notes\savedir.log` 可验证）；GBA 卡存档是 `<GBA 名>.srm`；
- 即时存档：`serialize=6,526,677 B`，存读档成功；读档前按核心 `SerializeSize` 挡长度不符的数据
  （melonDS 对 16 B 垃圾也返回 true）；
- 倒带禁用（6.5 MB/次 × 60 秒窗口 ≈ 1 GB）；游侠修改灰掉（melonDS 不发内存区）；
- 设置页 NDS 页签：屏幕布局/间距/触摸/控制台模式/直接启动 + BIOS 状态 + Slot-2。

### 2.4 NDS 分离式窗口 + 转轴

- NDS 页“屏幕呈现”：`分离式（真机间距 + 转轴）` / `贴合`，`settings.ndsview=Split|Combined`（默认 Split）；
- 前端把 256×384 切成两屏分别画，中间留 `NdsSplitGap=24`（以 256 宽为基准，≈屏高 12%），
  画机身槽 + 左右卷轴 + 连接条；`CurrentAspect=256/(384+24)`；
- 触摸坐标按“下屏实际绘制矩形”反算回 256×384 帧坐标；
- 截图：`_scratch\gb-long\nds-split2.png`、贴合模式 `nds-combined.png`。

### 2.5 窗口解锁

- 总设置新增 **窗口解锁**（`settings.windowfree=On/Off`，默认 Off）：
  载入 ROM 不再自动改尺寸、多开不再自动分屏；**拖画面即可移动窗口**（内容区 `WM_NCHITTEST`→`HTCAPTION`），
  边缘 10 逻辑像素仍是缩放热区；
- 实测：给窗口发 `WM_NCHITTEST`（客户区中心），Off→1（HTCLIENT）、On→2（HTCAPTION）、再 Off→1。

### 2.6 NDS ↔ GBA Slot-2 联动

- melonDS 通过 libretro **子系统**加载双卡（`SET_SUBSYSTEM_INFO`：`Slot 1/2 Boot`，ident=`gba`，2 个 ROM）；
- 前端新增 `retro_load_game_special`：NDS 页可选一张 GBA ROM（`settings.ndsgba=`，默认空=不插卡），
  载入时传 `[nds, gba]`；
- **坑**：melonDS 的 type 必须传 **1**（源码 `SLOT_1_2_BOOT=1`），传数组下标 0 会“返回成功但不插卡”；
- 实测（苍月的十字架 + 晓月圆舞曲）核心 stdout：
  `GBA game code: A2CJ`、`GBA ROM CRC32: BF6AB339`、
  `GBA save file: …\saves\Native\NDS\041.恶魔城…\005 Castlevania Akatsuki no Minuet.srm`；标题栏显示 `Slot-2：…`；
- 证据：`_scratch\nds-slot2b.out.txt`、`_scratch\gb-long\nds-slot2.png`。

### 2.7 修“空窗口打开 ROM 软件消失”

- 现象：启动 RetroTool（无 ROM）→ 文件→打开 ROM（或拖放）→ 进程直接消失；`RetroTool.exe <rom>` 启动则正常；
- 证据：WER 多次报 `RetroTool.exe` 崩溃于 **mgba_libretro.dll**、`0xC0000005`、offset `0xcecc2`（19:50/19:52/20:17/20:21）；
  用 `tools\bin\CrossCoreTest.exe - <rom>` 复现退出码 `-532462766`；打开 `RETROTOOL_SAVE_TRACE=1` 后日志停在
  `getSaveRamSize`（`SaveSram` 还没载入游戏就调 `retro_get_memory_size(SAVE_RAM)`）；
- 修复：`LibretroCore.GetMemoryData/GetMemorySize` 在 `!_loaded` 时返回空/0；`SaveSram` 按 `HasGame` 提前返回；
  `FlushRtc` 加 `_loaded` 守卫（防御）；
- 验证：`tools\bin\CrossCoreTest.exe` 5 条路径全过（空→GBA、空→NDS、GBA→NDS、NDS→GBA、GBA→GBA），修复后新增崩溃事件 **0**；
  交互式打开（`LoadRom`）与启动路径（`LoadInitialGame`）都覆盖。

### 2.8 修 GBA/GB 爆音

- **GBA 主因**：GB 的“静音→大电平 5ms 平滑”是平台无关的，GBA 音乐每个上升沿都触发：
  **2.5 秒 227 次 ramp**（≈90 次/秒），等于持续把波形前 5ms 换成线性插值 → 爆/糊；
- **GB 主因**：同一逻辑在 GB 整局生效：GB 20 秒 **1232 次 ramp / 36 次淡入**（Pokemon Silver 1301/14）；
- **修法**：
  1. `AudioPlayer.GapHeuristics` 按机种开（只 GB/GBC；GBA/NDS 关）；
  2. GB 侧再加两个条件：只在**开局 4 秒窗口**内、且必须**真静音 ≥20ms** 之后的第一下大跳变才 ramp；
  3. 输出**优先用核心原生采样率 32768**（GBA/GB/NDS 都是），打不开再退 48k/44.1k；
     `RETROTOOL_AUDIO_RATE_MODE=fixed` 可回退旧行为；
  4. 音量缩放挪到启发式之后（低音量也有上电保护，统计不受音量影响）；
- 验证（`smoke-info.txt` 的 `audio_input_rate/audio_stats`；`RETROTOOL_AUDIO_STATS=1` 写 `notes\audio-stats.txt`）：

| 用例 | 修前 | 修后 |
|---|---|---|
| GBA（马车）2.5 秒 | `ramps=227 gap=True` | **`ramps=0 gap=False`** |
| GB（Wario）20 秒 | `ramps=1232 fades=36` | **`ramps=1 fades=1`** |
| GBC（宝可梦银）20 秒 | `ramps=1301 fades=14` | **`ramps=4 fades=2`** |
| NDS | — | `ramps=0 gap=False` |

- 45 秒系统回放录音（`_scratch\audio-monitor.exe`）+ `_scratch\wav-clicks.exe` 分析：单样本尖峰 **0**、静音跳变 **0**；
  持续播放只有启动阶段 650 帧（≈20ms）欠载，之后为 0；
- **边界**：GB 的听感还等用户确认；如果仍有问题，下一步是给 GB 平滑做开关 / `RETROTOOL_AUDIO_TAP` 抓核心原始批次。

## 3. 资产 / 回滚点（2026-11-26 20:56）

| 项 | 值 |
|---|---|
| 前端 | `RetroTool.exe` = **289,792 B** @2026-11-26 20:45，SHA-256 `5A192FFE…E0D8` |
| GBA/GB/GBC 核心 | `cores\mgba_libretro.dll` = 3,004,545 B，`472DCAC2…`（未改） |
| NDS 核心 | `cores\melonDS_libretro.dll` = 3,726,336 B，`E173CF78…` |
| NDS BIOS | `system\bios7.bin` 16,388 / `bios9.bin` 32,768 / `firmware.bin` 262,144（`.bak` 是核心改写的备份） |
| 配置 | `linkmode=Off`、`bootanim=On`、`gbmodel=Auto`、`gbpal=Grayscale`、`sgbborders=On`、`ndsview=Split`、`ndstouch=Touch`、`ndsboot=On`、`ndsgba=`（默认不插卡）、`windowfree=Off` |
| 备份 | `_backup-menutabs-20261126_1946`（设置改版前）、`_backup-nds-20261126_2005`、`_backup-nds-window-20261126_2018`、`_backup-crashfix-20261126_2029`、`_backup-audio-gba-20261126_2037`、`_backup-gbsmooth-20261126_2045`；更早：`_backup-gbpal-*`、`_backup-gb-*`、`_backup-gbrtc-*`、`_backup-audio-boot-*` |
| 旧 exe | `_scratch\RetroTool_before_nds.exe`（268,800 B）、`_scratch\RetroTool_before_gbsmooth.exe`（289,792 B @20:34） |
| 测试工具 | `tools\bin\CrossCoreTest.exe`（加载路径矩阵）、`tools\bin\SettingsTabsTest.exe`、`tools\bin\MainFormStateTest.exe`、`tools\bin\StateFileTest.exe`、`tools\bin\AudioTest.exe`；脚本 `_scratch\gb-long.ps1`、`gb-soak.ps1`、`gbpal-test.ps1`、`gb-mbc-smoke.ps1`、`nds-touch-test.ps1`；音频 `audio-monitor.exe`、`wav-clicks.exe` |

## 4. 已知限制（诚实清单）

- **NDS 电池存档**：目录接线已验证（核心 init 取到 `saves\Native\NDS\<游戏>\`），但还没抓到“游戏写卡”的实例
  （口袋方块/苍月 30 秒内没写 `.sav`）；游戏内存档→关窗→续关未验；
- **苍月的游戏内奖励未验**：只验到核心真的挂上了 GBA 卡（gecode/CRC/`.srm` 路径），要玩到商店才能确认奖励；
- Slot-2 是**全局设置**（所有 NDS 游戏生效，默认关闭），不按游戏记忆；GBA 卡 `.srm` 未做回读验证；
- NDS：DSi 模式无 BIOS 未验；触摸只有鼠标（无真实触摸屏/摇杆/麦克风/合盖/换屏/无线联机/金手指/摄像头）；
- NDS 倒带禁用（状态 6.5 MB/次）；分离式间距固定 24/256；窗口解锁后的位置/大小不跨启动保存；
- GB：SGB 增强要 `sgb_bios.bin`（未提供）；GBC 色彩校正核心没选项；宝可梦水晶 +0.5s 的 0.16 阶跃按用户决定冻结；
- **GB 音频最新听感待确认**（已把 5ms 平滑收紧到“开局 4 秒 + 真静音”，若仍不对按 §2.8 末尾做 A/B）；
- melonDS 会改写 `system\firmware.bin`（存触摸校准/昵称），留 `.bak` 是核心行为；
- 换 ROM 的音频设备复用、平台分派只在本机验证，没有多设备/多分辨率回归。

## 5. 下一步（按优先级）

1. **用户确认 GB 听感**：正常则关掉这一项；若仍“糊/爆”，做 GB 平滑开关或 `RETROTOOL_AUDIO_TAP` 对比；
2. **NDS 存档与联动落地验证**：苍月商店奖励、GBA 卡 `.srm` 回读、NDS 游戏内存档多圈；
3. Slot-2 改按游戏记忆（per-ROM），默认仍是“不插卡”；
4. 分离式间距可调/按机型；窗口解锁位置/大小持久化；
5. 接新机种前先把 [3-机种与插件](3-机种与插件.md) §2 能力表做成数据（FC/NES 最省事）；
6. 联机恢复时从 [3.1.1.2 §3.14](3.1.1.2-联机-锁步移植.md) 的“数据阶段 host/join 不对称”接着做。

## 6. 踩过的坑（给下一次）

1. **空载时不能问核心要内存**：`retro_get_memory_size(SAVE_RAM)` 在 mGBA 没 `retro_load_game` 时会空指针
   （0xC0000005，用户看到“软件消失”）；`GetMemoryData/GetMemorySize` 已加 `_loaded` 守卫，加载流程回归用 `tools\bin\CrossCoreTest.exe`；
2. **音频启发式必须按机种 + 时间窗 + 静音门控**：GB 的 5ms 平滑对 GBA 是灾难（2.5s 227 次），对 GB 自己整局开也糊
   （20s 1232 次）；`GapHeuristics` 只给 GB/GBC，且只在开局 4 秒、真静音 ≥20ms 后触发；
3. **别固定 48k**：GBA/GB/NDS 核心都是 32768，线性重采样会额外失真；默认原生率，`RETROTOOL_AUDIO_RATE_MODE=fixed` 回退；
4. **melonDS 在 `retro_init` 缓存存档目录**：`GET_SAVE_DIRECTORY` 只问一次，换目录要重建核心；
   `RETROTOOL_SAVEDIR_LOG=1` 写 `notes\savedir.log`；
5. **melonDS Slot-2 的 type 是 1**（源码 `SLOT_1_2_BOOT`），不是数组下标；确认要看 stdout 的 `GBA game code`；
6. **libretro 核心选项值必须 UTF-8**：`StringToHGlobalAnsi` 走 GBK，带 `↑↓←→` 的调色板名会静默失效；
7. **TabControl 的坑**：`OwnerDrawFixed` 会把页签宽度固定（“总设置”→“总…”）；`Multiline=true` 时多出的行画在**上面**；
   窗口不够宽就加宽到 950 逻辑像素；
8. **`WM_NCHITTEST` 拖窗口**：只在窗口解锁且不在菜单/边缘热区时返回 `HTCAPTION`；探测就用 `WM_NCHITTEST` 发客户区中心；
9. **`PrintWindow` 前先 `SetProcessDPIAware()`**：否则 300% DPI 只能截到 1/3；
10. **`Start-Process -ArgumentList @($path)` 不会自动加引号**：路径含空格时前端会收到被拆开的参数
    （本次 NDS smoke 曾因此读到旧的 `smoke-info.txt`，误判 platform=GBA）。

## 7. 复现 / 回归命令

```powershell
$R='C:\Users\wxj85\Desktop\RetroTool'
# 构建
powershell -NoProfile -ExecutionPolicy Bypass -File "$R\build.ps1"
# 三平台冒烟（看 platform / av / audio_input_rate / audio_stats）
& "$R\RetroTool.exe" "<rom>" --smoke
# 加载路径矩阵（空窗口→GBA/NDS、跨核心、GBA→GBA）
& "$R\tools\bin\CrossCoreTest.exe" - "D:\...\晓月.gba"
& "$R\tools\bin\CrossCoreTest.exe" "D:\...\晓月.gba" "D:\...\苍月.nds"
# 设置选项卡结构/锁定
& "$R\tools\bin\SettingsTabsTest.exe"
# 存档/倒带回归（GB/GBC/GBA）
& "$R\tools\bin\MainFormStateTest.exe" "<rom>"
# 音频：录音 + 5ms 峰值 + 单样本尖峰分析；统计
& "$R\_scratch\audio-monitor.exe" "$R\_scratch\a.wav" 25
& "$R\_scratch\wav-clicks.exe" "$R\_scratch\a.wav"
# 关闭时落音频统计（underrun/fades/ramps）
$env:RETROTOOL_AUDIO_STATS='1'
# NDS Slot-2：设置页选 GBA ROM 后重开 NDS；或直接改 settings.txt 的 ndsgba=
```

## 8. 文档索引

- 前端/设置/窗口/音频：[1-前端与框架](1-前端与框架.md)（§4.0.1 音频、§4.4 设置选项卡、§4.5 多核心）
- GB/GBC：[3.2-其他机种](3.2-其他机种.md)
- NDS：[3.3-NDS](3.3-NDS.md)（§2.7 分离式、§2.8 窗口解锁、§2.9 Slot-2）
- 机种表/规划：[3-机种与插件](3-机种与插件.md)
- 总索引：[HANDOFF.md](../HANDOFF.md)
- 上午会话：[GB-GBC-handoff-20261126.md](GB-GBC-handoff-20261126.md)
