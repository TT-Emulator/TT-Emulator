# 【会话交接】GB/GBC 接入 + 开机画面 + 音频（2026-11-26）

> **项目总目标（必读）**：RetroTool = 像真机一样的 GBA/多机种模拟器 + 方便游玩/TAS/改 ROM 的工具；
> 验收以真机/参考实现（mGBA）为基准，游戏只作验收用例。详见 [0-项目总目标.md](0-项目总目标.md)。
>
> **本文性质**：2026-11-26 这一次会话的交接总结（像 [GBA联机handoff.md](GBA联机handoff.md) 那样），
> **同日晚间还有一次会话**（设置选项卡/NDS/窗口/崩溃+爆音）：见 [NDS与设置-20261126-handoff.md](NDS与设置-20261126-handoff.md)。
> 正式分层文档仍是 [3.2-其他机种.md](3.2-其他机种.md)、[1-前端与框架.md](1-前端与框架.md) §4.0。
> 本文回答：这次做了什么、现在到哪、下次从哪继续。
>
> **结论先行**：GB/GBC 第一版完成（真实 ROM 验收）；开机画面做成开关（GB/GBC 的 BIOS 由用户自备，
> 见 [BIOS放置说明](BIOS放置说明.md)）；打开 ROM 的通用爆音已修掉；个别宝可梦 ROM 的 APU 阶跃
> **按用户决定冻结不修**；联机仍暂停（[3.1.1.2 §3.14](3.1.1.2-联机-锁步移植.md)）。

## 1. 本次会话目标

1. 联机暂停，先把 **GB/GBC 兼容**做进 RetroTool；
2. 之后加 **开机画面开关**（GBA/GB 可选是否播放）；
3. 排查“每次打开 ROM 的一声小音爆”；
4. 用户提供真实 GB/GBC ROM（`D:\模拟器\gb&gba\rom\017 GBC ROMS GBC GAMES 260`）用于验收。

## 2. 做了什么

### 2.1 平台分派（GB/GBC 能跑）

核心**不需要改模拟逻辑**：mGBA 构建时 `M_CORE_GB=ON`，`retro_load_game` 用 `mCoreFindVF`
按 ROM 自动选 GBA/GB 核心。前端新增/修改：

| 文件 | 改动 |
|---|---|
| `src\Platform.cs`（新） | 平台枚举 GBA/GB/GBC；按扩展名 + ROM 头（GB logo、CGB flag 0x143、GBA 头）检测；ROM 过滤器；GB 家族判断；**GB 地址空间的内存区命名** |
| `src\MainForm.cs` | 载入前设平台；GB 强制关联机并置灰菜单；存档/RTC 目录按平台；标题 `[GB]/[GBC]/[GBA]`；窗口按核心 av 自适应；开机画面菜单 |
| `src\LibretroCore.cs` | `Platform` 字段；内存区名字按平台；`FlushRtc()`；音频批次诊断（`RETROTOOL_AUDIO_TAP`） |

细节：

- GB 机型固定：GB 卡 = DMG、GBC 卡 = CGB（不用 mGBA 的 Autodetect，避免 SGB 卡输出 256×224 + 边框）；
- 窗口：按 `av` 取比例（160:144 / 256:224 / 240:160），换 ROM 时只在比例明显不同才改；
- 联机：GB/GBC 下“工具 → 联机”置灰；即使配置里有 linkmode 也会被强制关掉。

### 2.2 存档 / RTC / 即时存档

- 电池存档：`saves\Native\{GB,GBC}\<游戏>\<游戏>.sav`（8 KB / 32 KB 实测）；
- **GB MBC3+RTC**：同目录 `<游戏>.rtc`（48 B）。libretro 没有标准 RTC 保存时机，
  mGBA 只在卸载时写，而窗口关闭是“先 SaveSram 再 UnloadGame”——所以给核心加了
  `RETRO_API void retro_rtc_flush(void)`（内部 `GBMBCRTCWrite`），前端存盘前调用；
- 即时存档：ROM 同目录 `.rhs`，文件内 `platform=` 记录平台；核心 serialize 已验证。

### 2.3 开机画面开关

- 菜单：`设置 → 开机画面（启动动画）`（勾选=播放，默认 On）；
- 持久化：`config\settings.txt` 的 `bootanim=On/Off`；
- 生效：载入前映射 `mgba_use_bios=ON` + `mgba_skip_bios=OFF/ON`；
- 文件：GBA 用 `system\gba_bios.bin`（已有）；GB/GBC/SGB 分别要 `gb_bios.bin`/`gbc_bios.bin`/`sgb_bios.bin`（用户自备）；
- 校验/安装：`tools\check-bios.ps1`；完整说明 [BIOS放置说明.md](BIOS放置说明.md)。

### 2.4 音频（爆音）

- 先用 `_scratch\audio-capture.exe`（WASAPI loopback 短录）看不到样本级跳变，误判为“流的开关问题”；
- 后来用户建议做**系统级波形监测**，新增 `_scratch\audio-monitor.exe`：连续录系统回放 +
  每 5ms 峰值 CSV + 墙钟时间戳 + 孤立尖峰检测；
- 真根因：GB 核心第一批音频里有一个**单样本 6045（≈0.18 满幅）**，被核心高通滤成
  “阶跃 + 100ms 衰减”，就是“啪”。`RETROTOOL_AUDIO_TAP=1` 抓到
  `batch=1 firstNonZero=18 peak=6045`；
- 修法（前端）：
  1. 设备常开：换 ROM 只 `Flush()`（清环 + 30ms 静音），不再 `waveOutClose/waveOutOpen`；
  2. 信号触发淡入：等到第一个 |x|≥1000 的样本再 10ms 线性淡入（旧实现淡入在设备打开时就被预填静音消耗完了）；
  3. 5ms 阶跃平滑：从 |x|<1200 跳到大电平（>1500）时做 5ms 线性过渡（方波边沿从大电平起跳，不受影响）；
  4. 关闭前排空缓冲再 `waveOutReset`。
- 结果：通用打开爆音消失（打开后 300ms 峰值 0.0000）；宝可梦金/银 0.16 → 0.04；
  **水晶 +0.5s 音乐中仍有一次 0.16**（前端无法在不误伤真实音头的前提下判断）。

## 3. 验收证据（2026-11-26）

| 用例 | 结果 | 证据 |
|---|---|---|
| GB 测试 ROM：mooneye tim00 / blargg cpu_instrs 01 | ✅ D/E OK、Passed；160×144 | `_scratch\gb-window-gb.png`、`gb-cpu01.png` |
| GBC 测试 ROM：cgb_sound 01 | ✅ Passed；内存区含 SRAM/WRAM2-7 | `gb-smoke-gbc.png` |
| 真实 ROM：Wario Land 1 / 3 | ✅ 标题/开场；`.sav` 8 KB / 32 KB | `_scratch\gb-real\wl1b-t8.png`、`wl3-t8.png` |
| 真实 ROM：宝可梦银（MBC3+RTC） | ✅ 彩色开场；`.sav` 32 KB + `.rtc` 48 B；RTC 两次运行 +26s | `pmsilver3-t15.png` |
| 批量冒烟：12 个 GB/GBC ROM | ✅ 12/12 加载运行，`error.log` 无增长 | 本会话运行记录 |
| 宝可梦 7 个 ROM | ✅ 全部运行；金/银/水晶有 APU 阶跃（见限制） | `_scratch\mon-poke.csv` |
| 核心序列化 | ✅ GB/GBC 202,816 B、GBA 462,912 B | `_scratch\core-probe.exe` |
| 开机画面 On/Off | ✅ On：GBA BIOS 动画；Off：直接进游戏自身开场 | `_scratch\boot-on.png`、`boot-off.png` |
| 音频（修后） | ✅ 打开后 300ms 峰值 0.0000；GBA 峰值 0.54 正常 | `_scratch\mon-fix.csv`、`mon-gold6.wav` |

## 4. 资产与回滚点

| 项 | 值 |
|---|---|
| 前端 | `RetroTool.exe` = **257,024 B** @2026-11-26 19:13 |
| 核心 | `cores\mgba_libretro.dll` = **3,004,545 B**，SHA-256 `472DCAC2…`（新增 `retro_rtc_flush`） |
| 核心备份 | `cores\mgba_libretro_gbrtc_20261126_1821.dll`；源码 `C:\dev\_backup-gbrtc-20261126_1825\` |
| 前端备份 | `C:\dev\_backup-gb-20261126_1815\`（GB 接入前）、`C:\dev\_backup-audio-boot-20261126_1832\`（音频/开机前） |
| 配置 | `config\settings.txt`：`linkmode=Off`、`bootanim=On` |
| 工具 | `tools\check-bios.ps1`、`_scratch\audio-monitor.exe`、`_scratch\core-probe.exe` |
| 文档 | [3.2-其他机种.md](3.2-其他机种.md)、[1-前端与框架.md](1-前端与框架.md) §4.0、[BIOS放置说明.md](BIOS放置说明.md) |

## 5. 已知限制（诚实清单）

1. **宝可梦金/银/水晶**：+0.2s/+0.5s 的 GB APU DAC 上电 DC 阶跃（0.16 满幅）。金/银已压到 ~0.04，
   水晶 +0.5s 仍有 0.16。**2026-11-26 用户决定：冻结不修**（改核心怕引入新问题）。
2. GB/GBC 开机画面需要自备 BIOS（CRC 必须过 mGBA 白名单）；没有时核心自动跳过，不报错。
3. DMG 调色板仍是灰度；SGB 未启用；商业 ROM 未做长测/通关。
4. 4 人联机、局域网、联机核同进程都未动（联机暂停）。
5. 只在本机验证，没有多设备/多分辨率/多 MBC 的系统回归。

## 6. 下一步（按优先级）

1. 用户 dump 好 BIOS 后：`tools\check-bios.ps1 -Path <dump> -Install`，再按 `设置 → 开机画面` 验证；
2. 真实 GB/GBC 长测：游戏内存档/读档、倒带、多圈、不同 MBC；
3. DMG 调色板 / 机型选项（mGBA 已有核心选项，前端补 UI）；
4. 联机恢复时：从 3.1.1.2 §3.14 的“XFER_X2=0 后数据阶段 host/join 不对称”接着做。

## 7. 本次教训（给下一次）

- **别用听感判断爆音**：系统级波形监测 + 5ms 峰值 CSV 才能看到“单样本阶跃”；
  音乐起音不是爆音，别把两者混在一起。
- **GUI 自动化的路径引号**：`Start-Process -ArgumentList @($path)` 不会自动加引号，
  路径含 `&`/空格时必须自己包 `""`（这是测试脚本的坑，不是前端）。
- **PowerShell 5.1 读 UTF-8 无 BOM 的中文脚本会乱码**：新脚本一律写 UTF-8 with BOM。
- **mGBA 只认官方 BIOS 的 CRC32**：网上找的 boot rom 会被静默跳过；别在文档里承诺“放进去就能用”。
- **启发性音频处理要克制**：一次淡入只能盖住第一下；再加更激进的检测会误伤真实音头，
  所以个别 ROM 的残留选择冻结，而不是无限调参。

## 8. 同日晚续（第二次会话）：GB 机型 / DMG 调色板 + 长测

用户选择继续“GB/GBC 长测 + DMG 调色板/机型 UI”，本轮只改前端（**核心没动**）。

### 8.1 做了什么

| 文件 | 改动 |
|---|---|
| `src\GbDisplay.cs`（新增） | 机型 5 档（Auto / Game Boy / SGB / CGB / AGB）+ mGBA 54 个调色板预设（与 `src/gb/overrides.c` 的 `_colorPresets` 同名同序） |
| `src\SystemSettingsForm.cs` | 新增“Game Boy / Game Boy Color 画面”分组：机型、默认调色板、SGB 边框（仅 SGB 机型可勾）；窗口 560×520 |
| `src\MainForm.cs` | `gbmodel/gbpal/sgbborders` 持久化；`ApplyPlatformOptions` 映射 `mgba_gb_model/mgba_gb_colors/mgba_sgb_borders`；改动后弹重载提示；smoke-info 增加这三项 |
| `src\LibretroCore.cs` | **`WriteCoreVariable` 改 UTF-8**（原 ANSI/936 导致带 `↑↓←→` 的调色板名对不上） |
| `tools\MainFormStateTest.cs` | 改成按实际 ROM 取平台名（原来写死 `.gba`/`"GBA"`），GB/GBC/GBA 都能跑同一套 113 项 |

### 8.2 证据

- 调色板：Grayscale 与改动前截图**逐字节相同**；DMG Green 主色 `139,161,74`、
  GB Pocket `164,178,164`、GBC Dark Brown ↑B `255,226,197`、GBC Reverse →B 黑白反转
  （后两个是箭头名，证明 UTF-8 通路）——`_scratch\gbpal\*.png`；
- 机型：SGB + 边框 On → `av=256x224`；边框 Off → `av=160x144`；
- 设置对话框：300% DPI 截图 `_scratch\gbpal\ui2.png`；不抢焦点改机型/调色板点“确定”→
  settings 写入 `Super Game Boy` / `GBC Reverse →B`，并弹出重载提示 `_scratch\gbpal\prompt.png`；
- 存档/倒带回归：GB（mooneye tim00）、GBC（Wario Land 3）、GBA（马车）各 **113/113 ok**；
- 真实游戏：Wario Land 1 三轮进到游戏内 FILE A/B/C 存档画面（`.sav` 8192 B）；
  宝可梦银三轮 `.rtc` unixTime 19:33:49→19:33:59→19:34:09（跨运行落盘 +10s/轮），`.sav` 三轮哈希一致；
- MBC 矩阵 10 种（0x00/01/03/06/10/13/19/1B/1C/1E）：10/10 运行、`error.log` 0 增长，
  电池存档按卡：MBC2 256 B、8 KB→8192、32 KB→32768、无 RAM 不生成。

### 8.3 资产 / 回滚

- 前端 `RetroTool.exe` = 262,144 B @19:23（`43CF636D…`）；核心未改（3,004,545 B `472DCAC2…`）；
- 改动前备份：`C:\dev\_backup-gbpal-20261126_1923\`（src + exe + settings.txt）。

### 8.4 留给下一次的坑

- **核心选项值必须 UTF-8**：ANSI 编码会让带非 ASCII 字符的选项被核心静默忽略；
- **GUI 自动化**：改 ComboBox 用 `CB_SETCURSEL` + `WM_COMMAND(CBN_SELCHANGE)`，
  点按钮 `BM_CLICK`；`PrintWindow` 截图前先 `SetProcessDPIAware()`（否则 300% DPI 只截 1/3）；
- `tools\bin\MainFormStateTest.exe` 会改 `config\settings.txt`（音量/失焦策略），跑完记得恢复用户设置。
