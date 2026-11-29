# 【会话交接】NDS 电池存档修复 + Slot-2 询问 + 状态卡带校验（2026-11-26 深夜）

> **项目总目标（必读）**：RetroTool = 像真机一样的 GBA/多机种模拟器 + 方便游玩/TAS/改 ROM 的工具；
> 验收以真机/参考实现（mGBA / melonDS）为基准，游戏只作验收用例。详见 [0-项目总目标.md](0-项目总目标.md)。
>
> **本文性质**：2026-11-26 **深夜**这一次会话的交接（用户在真机上试苍月之后报的三个问题）。
> 正式分层文档仍是 [1-前端与框架](1-前端与框架.md)、[3.3 NDS](3.3-NDS.md)。
>
> **结论先行**：
> 1. **苍月“游戏内存档→下次没了”的根因找到并修掉**：前端把**含中文的存档目录/文件名按 GBK** 传给 melonDS，
>    核心 `fopen` 失败**且不报错**，所以 `.sav` 一个字节都没写；只有“中文名 NDS 游戏”中招
>    （GBA/GB 的 `.sav` 是前端自己写的，走 .NET 宽字符，所以一直没事）。
> 2. 顺手补了 **关窗补写**：melonDS 的 SRAM 是“请求后 ≥2 秒、在下一次 `retro_run` 才落盘”，
>    暂停着关窗/存完 2 秒内关窗会丢最后一次写入。
> 3. **载入 NDS 时弹窗问要不要插 GBA 卡**（用户要的），`settings.ndsgbaask` 可关。
> 4. 即时存档现在**记下当时的 Slot-2 配置**；配置不同就拒绝读档并告诉用户怎么改回来
>    （原来直接崩——melonDS 的即时存档带着卡带状态，换卡带配置读档必崩）。
>
> **仍需用户确认**：真实“游戏内存档 → 关窗 → 再开 → 续关”。我这边只验到
> “核心确实把 SRAM 写进中文目录的 `.sav`（8192 B）”，以及 `.sav` 头部有游戏自己写的标记。

## 1. 根因与证据（先量后改）

### 1.1 对照矩阵（同一 ROM：苍月的十字架，游戏码 ACVJ，存档类型 EEPROM 8KB）

| 用例 | 修复前 | 修复后 |
|---|---|---|
| 英文存档目录 `NdsSaveFlow` + 跑 12 秒 | `NdsSaveFlow.sav` **8192 B** | `PlainAscii.sav` 8192 B |
| **中文存档目录** + 跑 10 秒 | **目录里一个文件都没有** | `041.恶魔城 苍月的十字架(简)(汉)(sh.sav` **8192 B** |
| 只跑 1.5 秒就关窗 | 没有文件 | 关窗补写 3.2 秒后 **8192 B** |
| 即时存档 | 6,526,677 B 存/读都“成功” | 同上（存/读 + 元数据） |

证据文件：`_scratch\nds-save-verify-20261126.txt`（脚本 `_scratch\nds-save-verify.ps1` 实时生成）。

写出来的 `.sav` 开头是 `DF C0 AD DE 02 00 00 00 …`（游戏自己在开机时写进 SRAM 的标记），
后面 8178 字节为 0 —— 说明 **EEPROM 写入本身是通的**，丢的是“从 SRAM 落盘到文件”这一步。

### 1.2 机制（melonDS 0.9.3 libretro，buildbot 2026-11-25，`4081e83`）

源码要点（`libretro.cpp` / `NDSCart_SRAMManager.cpp` / `NDSCart.cpp`）：

- `retro_init`：`GET_SAVE_DIRECTORY` 只问一次，存进 `char retro_saves_directory[4096]`；
- 存档路径 = `<save dir>\<ROM 文件名去扩展名>.sav`，`Platform::OpenFile` 就是 `fopen`（Windows 下按 ANSI 码页解释字节）；
- 游戏写 SRAM → `SRAMFileDirty` → `NDS::RunFrame` 里 `FlushSRAMFile()` → `RequestFlush()` 记时间戳；
- **`Flush()` 只在 `retro_run` 末尾调用，且要求“距请求 > 2 秒”才 `fopen(path,"wb")` 写盘**；
- `retro_unload_game` / `retro_deinit` **都不 flush**。

前端原来用 `Marshal.StringToHGlobalAnsi` 传字符串 → 本机（936/GBK）编出 GBK 字节；核心拿这串去 `fopen`
中文路径打不开、`fwrite` 也没发生，而且 `FlushSecondaryBuffer` 在 `fopen` 失败时**不打印任何东西**，
所以表现为“游戏里存档成功 → 下次没有存档”。

### 1.3 修复

`LibretroCore` 新增 `StringToHGlobalUtf8()`，以下三处全部改走 UTF-8（libretro 约定）：

1. `WriteStringPtr`（`GET_SYSTEM_DIRECTORY` / `GET_SAVE_DIRECTORY` / `GET_LIBRETRO_PATH`）；
2. `LoadGame` 的 `retro_game_info.path`；
3. `LoadGameSpecial`（NDS + Slot-2 GBA）每个内容的 `path`。

`GET_SAVE_DIRECTORY` 必须**在 `retro_init` 之前**设好（melonDS 在 init 里取一次），这条老逻辑没动。

## 2. 关窗补写（新）

`MainForm.FlushNdsSaveOnClose()`：关闭窗口时若是 NDS 且游戏在跑：

1. `Hide()`（用户看到的是“立刻关掉”）；
2. 静音后继续 `retro_run` 约 **3.2 秒**（`Thread.Sleep(8)` 节流），把最后一次 SRAM 推出去；
3. 再 `Dispose` 核心（`retro_unload_game` → `retro_deinit`）。

代价：NDS 退出时进程会多活 ~3.2 秒（窗口已经没了）。GB/GBA 不做这一步（前端自己写 `.sav`）。

## 3. 载入 NDS 时问要不要插 GBA 卡（新）

- `settings.ndsgbaask=On/Off`（默认 **On**）；`ndsgba` 仍是“上次用的 GBA ROM”。
- 载入 NDS（启动参数 / 文件菜单 / 拖放）时弹 `Slot2PromptForm`：
  `[选择…]`、`[不插卡]`、`[插卡并启动]`、`[以后不再询问]`、`[取消（=不载入）]`；
- 冒烟（`--smoke`）和自动化测试（`MainForm(..., skipSlot2Prompt: true)`）不弹窗；
- 设置 → NDS 页新增勾选框“载入 NDS 游戏时询问要不要插 GBA 卡”，可改回来。

交互实测（`tools\bin\Slot2PromptProbe.exe`，起真 `RetroTool.exe` 再发消息）：

```
PROMPT=ok
CONTROLS=[载入 NDS 游戏时，要不要插一张 GBA 卡（Slot-2）？][游戏：041.恶魔城 苍月的十字架(简)(汉)(sh]
         [GBA ROM：][005 Castlevania   Akatsuki no Minuet.gba][选择…][不插卡]
         [以后不再询问（可在 设置 → NDS 页改回来）][插卡并启动][取消]
CLOSED=cancel      → ALIVE_AFTER=False（取消 = 不载入）
CLICKED=插卡并启动  → ALIVE_AFTER=True （游戏正常起来）
```

## 4. Slot-2 配置变了不许直接读档（新）

- `StateSlotFile` 格式升到 **v4**（仍能读 v2/v3）：每个槽位多记 `Slot2`（存这张即时存档时的 GBA 卡路径，空 = 没插卡）。
- `LoadState` 读档前比对“存档记录的 Slot-2” vs “当前 Slot-2”：
  - 不一致 → 弹说明，**拒绝读档**，并给出改回来的路径（设置 → NDS → GBA 卡槽 → 清除/选择）；
  - 记录的那张 GBA ROM 已不存在 → 也拒绝，并提示找回那张 ROM。
- 为什么不做“自动按存档配置重开核心再读”：melonDS 在同一进程里 `retro_deinit` 后再 `retro_init`
  会撞静态状态，实测直接 `0x80000003` 死进程（`EXIT=-2147483645`，日志 `!! EVENT 0 ALREADY SCHEDULED`）。
  这个坑记在这里，别重复尝试；真要做得另起进程。

## 5. 改动清单

| 文件 | 改动 |
|---|---|
| `src\LibretroCore.cs` | `StringToHGlobalUtf8`；路径/环境字符串全 UTF-8（存档丢的根因） |
| `src\MainForm.cs` | 关窗补写；`MaybeAskSlot2`；`SaveState` 记 Slot-2；`LoadState` 校验 + 拒绝文案；`Slot2Label` |
| `src\StateSlotFile.cs` | 格式 v4：每槽位 `Slot2` 字段、`GetSlot2`/`SetSlot(..., string slot2)` |
| `src\Slot2PromptForm.cs` | 新增：载入 NDS 时的 Slot-2 询问框 |
| `src\SystemSettingsForm.cs` | NDS 页新增 `ndsgbaask` 勾选框 |
| `tools\NdsSaveFlowTest.cs` | 新增：真实 MainForm 里跑“载入→存/读档→落盘”的 NDS 存档流程测试（`--name/--nostate/--wait`） |
| `tools\Slot2PromptProbe.cs` | 新增：起真 exe，验证询问框出现/按钮/取消/插卡 |
| `_scratch\nds-save-verify.ps1` | 新增：中文/英文目录 + 急关窗三组落盘对照，输出 `_scratch\nds-save-verify-20261126.txt` |
| `tools\MainFormStateTest.cs` / `SettingsTabsTest.cs` / `CrossCoreTest.cs` / `NdsSaveFlowTest.cs` | 适配新构造参数（`skipSlot2Prompt`/`ndsGbaAsk`），并加一条“槽位记录 Slot-2 元数据”检查 |

## 6. 回归结果（本轮实跑）

| 用例 | 命令 | 结果 |
|---|---|---|
| GBA 存档/倒带回归 | `tools\bin\MainFormStateTest.exe <晓月.gba>` | **[done] all ok**（113 项） |
| GB 存档/倒带回归 | `tools\bin\MainFormStateTest.exe <Wario Land 1.gb>` | **[done] all ok** |
| NDS 即时存档（含 v4 元数据） | `tools\bin\MainFormStateTest.exe <苍月.nds>` | 槽位 5 记录 Slot-2 ✅；存/读档 ✅；倒带 5 条 **预期失败**（NDS 本来禁用倒带）；2 条标题文案检查在 NDS 下是老问题（读档成功、标题里也有“已读取 …”，是检测时机问题） |
| 跨核心加载矩阵 | `tools\bin\CrossCoreTest.exe` 4 条（空→GBA、空→NDS、GBA→NDS、NDS→GBA） | 全部 `exit=0` + `done` |
| 设置页签锁定 | `tools\bin\SettingsTabsTest.exe` | **[done] all ok**（NDS 页含新勾选框） |
| NDS 存档落盘 | `_scratch\nds-save-verify.ps1` | 中文目录/英文目录/急关窗 三组均 8192 B |

## 7. 边界与未做（诚实清单）

- **NDS 游戏内存档端到端**（游戏里存档 → 关窗 → 再开 → 续关）要用户再试一次；我验证的是
  “核心把 SRAM 写进了正确的中文路径 `.sav`（8192 B，头部带游戏写的 `DEADC0DF`）”。
- 关窗补写固定 3.2 秒、只对 NDS；如果嫌慢，可以改成“仅在暂停或 2 秒内有过写入时补写”（需要前端能感知写入，当前没有）。
- Slot-2 询问是**每次载入**问；勾“以后不再询问”就写 `ndsgbaask=Off`，设置里能改回来。
- 即时存档的 Slot-2 校验只对 NDS 生效；GB/GBA 的存档元数据字段为空；
- **老格式（v2/v3）的即时存档没有 Slot-2 记录**，读它们时不做卡带校验（保持老行为，可能仍会崩；新存的才是受保护的）。
- 分离式间距、DSi 模式、真实触摸屏/麦克风/合盖/换屏/无线联机/金手指仍未做（见 [3.3 §4](3.3-NDS.md)）。

## 8. 回滚点

| 项 | 值 |
|---|---|
| 备份目录 | `C:\dev\_backup-nds-save-20261126_2123\`（旧 `RetroTool.exe` + 改动前 `src\*.cs` + `tools\NdsSaveFlowTest.cs`） |
| 前端 | `RetroTool.exe` = 294,400 B @2026-11-26 21:35（含 UTF-8 路径修复 + 关窗补写 + Slot-2 询问 + 状态元数据）；之后又做了排帧修复，当前见 HANDOFF。SHA 每次构建会变，认大小+时间 |
| 核心 | 没动：`cores\melonDS_libretro.dll` = 3,726,336 B `E173CF78…`；`cores\mgba_libretro.dll` = 3,004,545 B `472DCAC2…` |
| 配置 | 新增 `ndsgbaask=On`（默认）；其它键不变 |

## 9. 复现 / 回归命令

```powershell
$R='C:\Users\wxj85\Desktop\RetroTool'
$nds='D:\模拟器\NDS\rom\004 恶魔城 汉化版3个 041-043\041.恶魔城 苍月的十字架(简)(汉)(sh.nds'
# 构建
powershell -NoProfile -ExecutionPolicy Bypass -File "$R\build.ps1"
# 存档落盘三组对照（中文/英文/急关窗）
powershell -NoProfile -ExecutionPolicy Bypass -File "$R\_scratch\nds-save-verify.ps1"
# 真实 MainForm 里的 NDS 存档流程（不弹槽位询问框）
& "$R\tools\bin\NdsSaveFlowTest.exe" "$nds" "$R\cores\melonDS_libretro.dll" --name "041.恶魔城 苍月的十字架(简)(汉)(sh" --nostate --wait 10000
# Slot-2 询问框（起真 exe；--accept 会点「插卡并启动」）
& "$R\tools\bin\Slot2PromptProbe.exe" "$R\RetroTool.exe" "$nds"
& "$R\tools\bin\Slot2PromptProbe.exe" "$R\RetroTool.exe" "$nds" --accept
# 设置页签 / 跨核心 / 存档回归
& "$R\tools\bin\SettingsTabsTest.exe"
& "$R\tools\bin\CrossCoreTest.exe" - "$nds"
& "$R\tools\bin\MainFormStateTest.exe" <gba/gb rom>
```

## 10. 下一步

1. 用户用苍月跑一圈“游戏内存档 → 关窗 → 再开 → 续关”确认 `.sav` 回读；
2. 走到商店确认 Slot-2 奖励（现在插卡前会先问，流程更顺）；GBA 卡 `.srm` 回读也顺手验一下；
3. Slot-2 改按游戏记忆（per-ROM），默认仍是“不插卡”；
4. 关窗补写做成按需（能感知 SRAM 写入时再补），把 NDS 退出延迟降下来；
5. 接新机种前把 [3-机种与插件](3-机种与插件.md) §2 能力表做成数据。
