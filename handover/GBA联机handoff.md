# 【会话总结】GBA 联机 handoff（2026-11-02）

> **项目总目标（必读）**：RetroTool = 像真机一样的 GBA/多机种模拟器 + 方便游玩/TAS/改 ROM 的工具；
> 验收以真机/参考实现（mGBA）为基准，游戏只作验收用例。详见 [0-项目总目标.md](0-项目总目标.md)。
>
> **本文性质**：不是新的层级分项，而是 **2026-11-02 这次会话的交接总结**。
> 正式分层文档仍是 [3.1.1.2 联机 · 锁步移植](3.1.1.2-联机-锁步移植.md)；
> 本文只回答“这次会话做了什么、现在到哪、下次从哪继续”。
>
> **结论先行**：本机双进程 2P 已经能进正赛并跑完一圈；准备页仍有约 10 秒的
> 模式抖动（不影响正赛）；局域网真实游戏未通过。当前可用核心已备份并回滚。

## 1. 本次会话目标

用户要求：把 **mGBA 独立版的 GBA 联机功能**移植到 RetroTool 的 GBA 模拟器；
mGBA 是单进程多窗口，RetroTool 是每个窗口一个进程；本机跑通后再做局域网多设备。

本次会话从“旧 netlink 引擎真实游戏不认对端”开始，最终做到：

- 本机双进程：准备页 → P1/P2 → GAME SELECT → PLAYER SELECT → 正赛跑圈；
- 两边 60fps，音频队列 3~30ms；
- 失败后重载能重新连（会话清理/看门狗）；
- 局域网：链路测试 / 帧对齐可用，真实游戏未通过。

## 2. 做了什么（按时间顺序）

### 2.1 移植 mGBA `GBASIOLockstep` 到跨进程

新增核心模块：

- `C:\dev\netlink-full\mgba-netlink\src\gba\sio\lockstepipc.c`
- `...\include\mgba\internal\gba\sio\lockstepipc.h`

做法：

| mGBA 单进程 | RetroTool 跨进程 |
|---|---|
| `GBASIOLockstep` 结构体 | 命名共享内存 `Local\RetroToolLS3_<port>` |
| `mLockstep.lock/unlock` | 命名互斥体 |
| 核心线程 wait/signal | 每节点命名事件 + 周期级阻塞 |
| `addCycles/useCycles` | 共享 `cyclesPosted/awake` |
| 对端寄存器 | 共享 `node[i].siocnt/rcnt/mode/multiSend` |

驱动只挂 **MULTI + NORMAL**（与 mGBA `MultiplayerController` 一致），不挂
JOYBUS/RCNT；`attachedMulti/Normal` 裁决 `SD`。

### 2.2 性能问题（联机卡顿）

- 根因之一：联机时前端仍用**音频队列做节拍**，队列 >30ms 就每帧睡到 80ms，
  把另一个进程的锁步等待拖死（host 4~8fps、音频队列 110ms）。
- 修复：联机模式固定 60fps 帧节拍，不走音频队列；音频环形缓冲预填 30ms；
  锁步空闲不再每 2000 周期阻塞；单次等待上限 2ms（后调 6ms 再回 2ms）。
- 结果：准备页/正赛两边 60fps，`notes\perf-<pid>.txt` 里 `fps=60`、
  `audio_q=3~30ms`。

### 2.3 每拍结果队列（关键）

准备页能连、进选人却“连接失败”的根因：子机在两帧之间 Sleep，host 的
4~5 次/帧传输它只能接住最后一次，漏拍累积后游戏判链路失败。

实现：

- `GBASILShared` 增加 `finishSeq + results[128]`；
- host 每次 `_finishTransfer` 把 `SIOMULTI0-3 / SIOCNT / mode` 压进环形队列；
- 子机在 `_processEvents` 里 `_drainResults()`，从 `appliedSeq+1` 补到
  `finishSeq`，逐拍写回、清 busy、按 IRQ 位抬中断；
- 子机不再自己写 `multiRecv`。

验证：join `result fin=4423 applied=4423 backlog=0`；马车能进
GAME SELECT → PLAYER SELECT，不再弹连接失败。

### 2.4 失败后重载连不上 / 输入短暂无效

- 失败/关窗后旧 `present` 节点和 `attached` 计数残留 → 新 join 占不到槽；
- host 重载时同名共享内存已存在 → 直接报“session already exists”；
- 修复：30 秒看门狗清死节点、按 `present/mode` 重算计数；host 可接管
  旧会话（旧 host 已死或同进程）；join 附着前清旧子机节点。

### 2.5 准备页模式抖动（未解决，已知边界）

日志（host 10108）在准备页反复出现：

```text
att=2 am=1 self=8 peer=2   ← 一边 GPIO、一边 MULTI
att=2 am=0 self=8 peer=8
att=2 am=2 self=2 peer=2   ← 对齐后才 starts 开始涨
```

`att=2` 全程不变，断的是**游戏的模式探测**，不是会话。mGBA 单进程多核的
`attachedMulti/Normal` 是原子更新；两进程各自切模式，准备页会错位，约 8 秒
不稳、12 秒游戏判失败。正赛不再切模式，所以稳定。

尝试过“模式栅栏”（`_driverLoad` 等对端 25ms）：

- 所有模式都等：准备页 20 秒都到不了 P1/P2；
- 只拦 MULTI：能对齐、`starts` 也涨，但游戏仍停在连接说明页。

**结论：驱动里 sleep 不可行，已回滚。** 要修需在 `sio.c` 的 `_switchMode`
之前做双方“模式意图”握手，或把联机核放同一进程。

## 3. 当前状态

| 项 | 状态 |
|---|---|
| 本机双进程 2P | ✅ P1/P2、GAME SELECT、PLAYER SELECT、正赛跑圈 |
| 帧率/音频 | ✅ 两边 60fps，audio_q 3~30ms |
| 准备页 | ⚠️ 约 8s 抖动、12s 断开；不影响正赛 |
| 局域网 | ⚠️ 测试 ROM/帧对齐可用；真实游戏 P1/P2 未出现 |
| 失败后重载 | ✅ 会话清理/看门狗已修 |
| 4 人 | 协议/共享内存支持，前端入口和真实游戏未验收 |

## 4. 产物与回滚点

| 项 | 值 |
|---|---|
| 可用核心 | `cores\mgba_libretro_working_20261102_2158.dll` |
| 大小/SHA-256 | 2,993,676 B / `84DF56A0788CD29490E597ED60275F3E7B3ED1580405344A1FAAC5810325C3D0` |
| 当前 `cores\mgba_libretro.dll` | 已恢复为该版本（同一 hash） |
| 源码备份 | `C:\dev\_backup-working-20261102_2158\lockstepipc.c/.h` |
| 前端 | `RetroTool.exe` = 248,320 B（联机固定 60fps 节拍 + perf 日志） |
| 核心源码 | `C:\dev\netlink-full\mgba-netlink` |
| 构建输出 | `C:\dev\build-netlink3` |
| 诊断日志 | `notes\perf-<pid>.txt`、`notes\lockstep-<role>-<pid>.txt` |

## 5. 复现 / 继续调试

```powershell
$r='C:\Users\wxj85\Desktop\RetroTool'
$rom='<马里奥赛车.gba>'
Start-Process "$r\RetroTool.exe" -ArgumentList @($rom,'--link-host','25531')
Start-Sleep -Milliseconds 900
Start-Process "$r\RetroTool.exe" -ArgumentList @($rom,'--link-join','127.0.0.1:25531')
```

- 准备页出现 P1/P2 后**尽快按 A**，不要停 8 秒以上；
- 不要开 `RETROTOOL_LS_TRACE=1` 玩（每秒几千行日志会拖慢）；
- 看 `notes\lockstep-*.txt`：
  - `att=2 am=2` 正常；
  - `starts` 涨 = 游戏开始传输；
  - `result backlog=0` = 子机没漏拍；
  - `am` 掉到 0/1、`self/peer` 模式不一致 = 准备页探测抖动。

## 6. 下一步（按优先级）

1. **原子模式切换**（修准备页抖动）  
   在 `sio.c` 的 `_switchMode` 之前加双方“模式意图”握手：两边先发布想切的
   模式，等对端也到同一意图（带超时），再同一模拟时刻切换。不要再用驱动
   `_driverLoad` 里 sleep 的方案。
2. **局域网真实游戏**  
   目前 TCP 镜像/帧屏障能对齐测试 ROM，但马车仍停在连接页；需要把本地结果
   队列也用于局域网节点，并调 ack/快照频率。
3. **4 人前端入口**  
   共享内存/协议支持 4 节点；前端仍是 2 开入口。
4. **正赛长测**  
   目前只跑完一圈；要测多圈、道具、断线重连、不同 ROM（宝可梦/街霸）。

## 7. 本次会话的教训（给下一次）

- 截图/日志“连上了”不等于“游戏认了”；要看 `starts/fin`、`att/am`、`backlog`。
- 性能问题要先分清是**前端节拍**还是**锁步等待**；`perf-*.txt` 能直接定位。
- 跨进程锁步的硬伤是“子机在两帧之间睡觉”；结果队列是必要补丁。
- 调参（等待/超时/增量）只能改善漏拍比例，不能替代队列/原子模式切换。
- 任何核心实验前备份 DLL + 源，失败立即回滚；不要让用户拿到半成品。

## 8. 第二轮（2026-11-02 22:15-23:00）：原子模式切换 + 心跳修复

用户明确要求“做原子模式切换”，于是把 3.8 的建议真正实现并做了 A/B。

### 8.1 做了什么

1. **原子模式切换（已实现，默认关）**
   - `struct GBASIO` 加 `modeSwitchHook`；`sio.c::_switchMode` 在 `unload/load` 前调用；
   - `lockstepipc.c` 用共享块 `switchGen/switchArrived/switchMode[]` 做两边会合，
     带 4 条死锁保护（只在 `ta==IDLE`、对端已切走不等、超时撤销、等待不持锁）；
   - 开关 `RETROTOOL_LS_ATOMIC_MODE=1`（默认关），上限 `RETROTOOL_LS_MODE_BARRIER_MS=8`。
2. **修掉会话 30 秒假死（真 bug）**
   - 旧看门狗把“活着但几十秒没碰 SIO 的对端”当死节点清掉：标题页 36 秒 `att 2→1→0`；
   - 修复：`GBASILFrame` 每帧戳 `node[self].lastSeen`；
   - 修后：标题/菜单停留 2 分钟 `att=2`；准备页不按任何键存活 90 秒以上。
3. **加了诊断**：状态日志新增 `sw/swto/swfast/swskip/swmax mf/pf`。

### 8.2 关键数据（本机双开马车）

| 指标 | 值 | 含义 |
|---|---|---|
| `sw`（成功会合） | 0 / 18 次切换 | 栅栏几乎不会合 |
| `swto`（超时） | host 11 / join 1 | 等不到对端 |
| 帧差 `mf-pf` | 3~5 帧（50~80ms） | 栅栏只等 8ms，必然超时 |
| 准备页存活（旧核心） | 36 秒 | 假死 bug |
| 准备页存活（新核心） | 90 秒+ | 心跳修复生效 |

按 A 的失败率（同一核心、同一条按键路径，6 次/组）：默认关 **4/6 成功**，
开栅栏 **3/6 成功**（样本太小，只能说没收益、不能证明更差）。
失败表现：一边切 GPIO、一边仍 MULTI（`am=1`），副机白屏、主机弹“连接断开”。
原始记录：`_scratch\apress-rate.txt`、`_scratch\apress-rate-atomic.txt`。

### 8.3 结论

- **原子模式切换不是准备页/按 A 失败的根因**；根因是两个进程的模拟时间差 3~5 帧，
  栅栏再原子也等不到对端。
- 正确的下一步是**让两个进程的模拟时间对齐**（帧锁 / 同进程联机核），不是在
  `_switchMode` 里加等待。
- 心跳修复是这一轮的实际收益：会话不再假死，准备页有足够时间操作。

### 8.4 第三轮（22:55-23:05）：帧锁 + 同帧提交（默认关）

3.9 结论说“帧差 3~5 帧”，于是加帧锁（每帧等对端追到 1 帧内，上限 40ms），
并把模式栅栏的放行条件加上“对端帧号 ≥ 本机帧号”（同帧提交）。

| 配置 | 帧差 | 按 A 成功（4 次） |
|---|---|---|
| 帧锁 + 原子 | **0~2 帧** | 2/4 |
| 帧锁 + 非原子 | **0~2 帧** | 2/4 |
| 都不开 | 3~5 帧 | 4/6 |

**帧锁机制有效（帧差压到 ≤2），但按 A 成功率没提高**，且 6~14% 的帧撞到 47ms 上限。
所以默认关。结论：按 A 失败不是时间差问题，而是两边握手状态不同步（A 键生效帧不同 +
MULTI 通路是“母机预载子机上一拍”的单向近似）→ 根治要**联机核同进程**。

### 8.5 新产物

| 项 | 值 |
|---|---|
| 新核心 | `cores\mgba_libretro.dll` = 2,999,930 B，`EA849BC2...`（帧锁+同帧提交，默认关） |
| 备份 | `cores\mgba_libretro_heartbeat_20261102_2246.dll`、`C:\dev\_backup-framelock-20261102_2258\` |
| 源码备份（第二轮） | `C:\dev\_backup-heartbeat-atomic-20261102_2246\` |
| 回滚基线 | `cores\mgba_libretro_working_20261102_2158.dll` + `C:\dev\_backup-pre-atomic-20261102_2221\` |
| 工具 | `tools\lsctl.ps1`（含 `-Atomic/-FrameLock`）、`tools\ls-ab.ps1` |
| 记录 | `_scratch\apress-rate.txt`、`apress-rate-atomic.txt`、`framelock-rate.txt` |

### 8.6 当前推荐

1. **日常用当前核心**（默认配置：心跳修复生效，帧锁/原子都关）——准备页可稳定停留
   90 秒以上，按 A 约 2/3 成功。
2. **要根治按 A/进选人**：做“联机核同进程”（host 进程 2~4 核，窗口只做 IO），
   这是唯一能同时解决时间差、模式切换、漏拍的架构方案。
3. 已有诊断（`sw/swto/fl/flto/mf/pf`、`framelock` 行）保留，方便下一步直接量。

## 9. 2026-11-12 会话：测试脚本 + 街霸根因（**新会话从这里接**）

### 9.1 这一轮做了什么（按时间）

1. **测试脚本工具链**（交付物，别再用人工点）：
   - `tools\lsvision.ps1`（画面指纹/截图/发键）、`tools\ls-tpl.ps1`（建模板）、
     `tools\gba-link-test.ps1`（马车/街霸跑 N 轮 + 判定 + 截图 + JSON）、`tools\templates\{mk,sf}`；
   - 文档 [3.1.1.3](3.1.1.3-联机-自动化测试.md)：按键路径、判定标准、10 条踩坑清单。
2. **街霸路径定案**：标题 → START → MODE MENU → **V.S.** → GAME LINK → YES。
   **街霸只有多卡 VS，没有单卡模式**（用户确认；旧文档“单卡下载”作废）。
3. **mGBA 0.10.5 基准跑通**：双窗口 → 两边进 1P/2P 选人 → VS MENU。
   抓到逐拍握手值：node0 `FEFE 3427 CBD4 0000 0001 0002 0001 …`、node1 `3421 CBDA …`。
4. **找到并修掉街霸握手卡死的根因**（本轮最重要）：
   - 现象：host 的 `SIOMLT_SEND` 恒 `FEFE`，join 在发 `0000/3404/CBF6…`，~15 拍就停；
   - 根因：引擎在 STARTING/STARTED 把 `SIOMULTI0-3` 清成 `FFFF`，而 guest 在 FINISHED 之前
     就读这 4 个寄存器 → 永远读空 → 判“没对端”；
   - 修法：母机 STARTING 预载完**立刻**写 `SIOMULTI`；子机 STARTED 不再清 `FFFF`；
   - 效果：host/join **都**发出 `FEFE 34xx CBDx 0000 0001 0002 0001` 循环（与 mGBA 同构），
     `starts` 15 → **60~210**，两边稳定 `am=2`。

### 9.2 现在到哪

- **街霸**：握手跑对了，但约 60 拍后停住、画面黑屏（还没进 VS/选人）；
- **马车**：本轮修复同样影响马车，**尚未做 10 轮回归**（必须先补）；
- **核心**：`cores\mgba_libretro.dll` = 3,003,423 B，`4FEEB2B5…C7A8226`；
  备份 `cores\mgba_libretro_siofix_20261112_2207.dll`、`C:\dev\_backup-siofix-20261112_2207\`。

### 9.3 下一步（按顺序，细节在 3.1.1.2 §3.13）

1. **查“60 拍后为什么停”**：每秒采样 `starts/finishSeq/appliedSeq/waitMask/to`，
   区分“漏拍 / 超时累计 / 游戏主动放弃”；把 stall 前 20 拍与 mGBA 同序号对比。
2. **马车 10 轮回归**（确认修复没把马车弄差）。
3. 街霸进 VS 后补 `sf\vs`、`sf\char_select` 模板，把 `pass` 判据接上。
4. 之后：4 人、局域网、或联机核同进程。

### 9.4 复现命令

```powershell
$R='C:\Users\wxj85\Desktop\RetroTool'
# 街霸（必须带栅栏）
$env:RETROTOOL_LS_MODE_BARRIER_MS='120'
$env:RETROTOOL_LS_SIOTAP='1'          # 需要逐拍抓包时再加
powershell -NoProfile -ExecutionPolicy Bypass -File "$R\tools\gba-link-test.ps1" -Game sf -Runs 3 -Atomic 1
# 马车（默认配置）
powershell -NoProfile -ExecutionPolicy Bypass -File "$R\tools\gba-link-test.ps1" -Game mk -Runs 10
```
