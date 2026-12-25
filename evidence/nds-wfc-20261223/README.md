# NDS WFC 前端候选原始证据 · 2026-12-23

> **项目总目标**：RetroTool（TT Emulator）是 Windows 多机种模拟器；当前前沿实验之一是 NDS 真实 WFC 路径。
> **上级文档**：[HANDOFF](../../HANDOFF.md) · [5.8 实现交接](../../handover/5.8-实现-NDS-WFC前端独立profile与双实例在线搜索-20261223.md) · [3.43 核心标注](../../handover/3.43-核心ttver版本标注.md)。
> **本文范围**：只归档并独立复算 2026-12-23 WFC 前端候选的原始运行证据；不修改代码、不重跑游戏、不证明真实对局。

## 1. 结论和边界

**留存证据能证明的**：实验版 `RetroTool_WFC.exe` 从新 profile 走到了 WFC 搜索画面；两个不同
profile 的普通前端进程先后进入 `Searching… / REGIONAL`，在留存原始帧的时间范围内同时在线搜索
约 **114.1 秒**（5.8 交接按内部计数记作约 115 秒）；画面约 60 fps；两端最终 `wfcsettings.bin` 哈希不同。

**没有证明的**：原始帧里没有任何真实对手、选车、选赛道、比赛或 1× 游戏计时。它只证明到“在线搜索等待页”，
不能写成“真实联机成功”。正式 `RetroTool.exe`、核心、WiFi 服务在本轮 WFC 前端实验中没有被替换/重编；
可执行文件与核心 DLL 不存进 Git，只登记哈希。

## 2. 被测二进制（不是仓库里的文件）

见 [`tested-binary-sha256.txt`](tested-binary-sha256.txt)：

| 文件 | 字节数 | SHA-256 | 说明 |
|---|---:|---|---|
| `RetroTool_WFC.exe` | 1,198,080 | `870089E64AEEB55996B3DE30D4CEF38F836EA9E71B5F755DD2CFCF9C791FF11C` | 2026-12-23 WFC 并行实验版，非正式入口 |
| `RetroTool.exe` | 1,193,472 | `BFB48315771E70C624E15679972FEB795943610BA03B8714056AC6B84579D45F` | 正式入口，未被替换 |
| `melondsds_libretro.dll` | 9,720,433 | `216949DCBD7DDCC24C618E2FD59E726E53E6B04BFBDAE2EA35D95999B358A376` | 固件测得的已部署核心 |
| `RetroToolNdsWifiService.exe` | 729,929 | `8C02FEE12FCE37DA0C22CB50161584B067311255325C311AC5474CD1A187073A` | 配套服务，未被替换 |

## 3. 单实例：新 profile → Wi‑Fi ID → 搜索页

- `gui-auto9-frames/raw-004740.png`（11:18:38.216，SHA-256 `4A989863A0D8E0AF…`）显示
  **“The Wi-Fi ID from this Nintendo DS has been saved to the Game Card.”**，说明新 profile 生成了自己的卡带 WFC 标识。
- `gui-auto10-frames/raw-006300.png`（11:20:45.383，`D6139C362040C936…`）与
  `raw-006660.png`（11:20:51.399，`3637497685A922F3…`）显示
  **“Searching for opponents. Please wait a moment.” + `Searching…` ×3 + `REGIONAL`**。
- 同轮保存的 [`gui-auto10-core.txt`](gui-auto10-core.txt) 有 **133** 条 `slirp: response packet`
  （11:19:31.837–11:20:49.122）、1 条 `Initialized indirect-mode Wi-fi support`、2 条
  `Flushed 2304-byte WFC settings`。说明流量走的是核心的 libslirp（indirect Wi‑Fi），不是本地 netpacket。
- 这一步只是单实例搜索等待页；没有对手画面。

## 4. 双独立 profile：同时在线搜索

| 项目 | A | B |
|---|---|---|
| profile | `dualA` → key `duala-be617cbf` | `dualB` → key `dualb-c34ecad1` |
| 前端配置日志 | `WFC-duala-be617cbf`, `network=indirect`, `dns=178.62.43.212`, `mac=from-username` | `WFC-dualb-c34ecad1`, 同配置规则 |
| 启动（[`nds-wfc.log`](nds-wfc.log)） | 11:24:13.026 | 11:26:14.655 |
| 留存的第一张 `Searching / REGIONAL` 原始帧 | `gui-dualA-frames/raw-003240.png` @ 11:25:07.390 | `gui-dualB-frames/raw-003360.png` @ 11:27:10.995 |
| 留存最后一张原始帧 | `gui-dualA-frames/raw-017460.png` @ 11:29:05.078 | `gui-dualB-frames/raw-010200.png` @ 11:29:05.322 |
| 结束前搜索截图 | `raw-017160.png` @ 11:29:00.059，`b55d64faa553ff63…` | `raw-009900.png` @ 11:29:00.304，`b55d64faa553ff63…` |
| 最终 WFC settings SHA-256（2304 B） | `B596F98F58E98A6D…` | `083E22A553D99DDB…` |

**A 与 B 的留存搜索窗口重叠 = 114.082 秒**（`min(A末,B末) − max(A首,B首)`，见 `verification.txt`）。
`profile-wfcsettings/` 保存了 3 个合成测试设置文件（`autotest10`、`duala`、`dualb`），三者哈希互不相同；
这些是自动化测试 profile，不含用户正常存档/正常 WFC 设置。

### 帧率：留存证据的独立复算

原始帧文件名每 60 帧递增一次，留存时的原始 `mtime` 是程序写帧时间。Git 不保存工作树 `mtime`，
所以 `frame-mtime.tsv` 记录了创建证据副本时从原始捕获目录读到的 902 个 PNG 的原始时间戳
（Unix ns + UTC+8 文本）；`verify_evidence.py` 一律读这张表，不依赖克隆后的文件时间。
对证据指定的 11:28:26–11:29:00（UTC+8）窗口：

| 进程 | 窗口首末原始帧 | 帧号增量 | 时间差（记录的原始 mtime） | 平均 fps |
|---|---|---:|---:|---:|
| A | `raw-015180` → `raw-017100`（33 个采样） | 1,920 | 32.090 s | **59.832** |
| B | `raw-007860` → `raw-009840`（34 个采样） | 1,980 | 33.095 s | **59.828** |

5.8 交接记录的是程序内部帧计数的约 **59.96 fps**；上表是用留存 PNG 的写入时间独立复算的
**约 59.83 fps**。两种口径都显示约 60 fps 稳定出帧，但不应把 59.96 写成留存文件可直接复算出的唯一数字。
即使 PNG 转储正常，也不能替代游戏计时 1× / 对局验收。

### 日志的诚实边界

- [`gui-auto10-core.txt`](gui-auto10-core.txt) 与 [`gui-dualA-core.txt`](gui-dualA-core.txt) 是当时保存的核心日志：
  A 日志有 152 条 libslirp 响应（11:24:45.127–11:26:06.543），**保存的日志比 A 的原始帧早结束**；B 没有单独保存的核心日志。
- [`core-log-slice-112400-112906.txt`](core-log-slice-112400-112906.txt) 是从共享 `notes/core.log` 按时间截取的
  1,175 行（11:24:00–11:29:06），不是完整单进程日志；可查结束时的 `SignalStop(External)`/`retro_deinit` 等。
- 原始帧和独立日志不互相冒充；不能用 `gui-dualA-core.txt` 的 152 条响应声称覆盖整段 114 秒。

## 5. 目录内容

| 路径 | 内容 |
|---|---|
| `gui-auto9-frames/` | 189 张 256×384 PNG（每 30 帧一采），含新卡带 Wi‑Fi ID 保存提示 |
| `gui-auto10-frames/` | 252 张 PNG（每 30 帧一采），含单实例 `Searching / REGIONAL` |
| `gui-dualA-frames/` | 291 张 PNG（每 60 帧一采），A 从启动到 11:29:05 |
| `gui-dualB-frames/` | 170 张 PNG（每 60 帧一采），B 从启动到 11:29:05 |
| `gui-auto10-core.txt`、`gui-dualA-core.txt` | 上述两轮保存的核心诊断日志原文 |
| `nds-wfc.log` | 当天前端 WFC 配置日志原文（profile/key/用户名/选项/DNS；含自动化输入时间表） |
| `core-log-slice-112400-112906.txt` | 共享 `notes/core.log` 的最终双实例时间窗切片（派生文件） |
| `profile-wfcsettings/` | 仅 3 个合成测试 profile 的 2304 B WFC 设置，用来重算不同身份 |
| `tested-binary-sha256.txt` | 测试时实际文件哈希；二进制本身不在仓库 |
| `frame-mtime.tsv` | 902 张原始 PNG 的捕获时 `mtime_unix_ns` 与 UTC+8 文本（Git 不保留文件时间） |
| `verify_evidence.py`、`verification.txt` | 对上述留存文件的自动复算脚本与输出（本次结果 PASS） |
| `SHA256SUMS.txt` | 本证据包除自身外所有文件的 SHA-256 |

不含 ROM/BIOS、正式存档或可执行文件。日志含本机测试路径和自动化按键记录；WFC settings 是 2026-12-23
新建的合成测试 profile，已脱开产品运行目录，不应当作可用联机身份传播。

## 6. 复算

```powershell
python .\evidence\nds-wfc-20261223\verify_evidence.py

# 查包内文件未被改动（在证据目录运行）
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $name).Hash -ne $hash.ToUpper()) { throw "Mismatch: $name" }
}
```

脚本在同一目录的 PowerShell、cmd（`python verify_evidence.py`）或 Linux/macOS 均可运行；它从
`frame-mtime.tsv` 读取原始时间戳，因而在全新克隆（工作树时间已变）中仍能复算帧率/重叠。
本次运行退出码 0，输出见 [`verification.txt`](verification.txt)。复算只校验留存材料的一致性，
不重跑游戏，也不把“搜索页稳定”升级成“匹配对手/比赛计时通过”。

开发分支的证据提交不改变 `master` 上的前端/核心/部署状态；实验结论仍以 5.8 交接的边界为准。
