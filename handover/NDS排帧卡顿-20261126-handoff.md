# 【会话交接】NDS 手感“慢半拍/轻微卡顿”定位与修复（2026-11-26 深夜）

> **项目总目标（必读）**：RetroTool = 像真机一样的 GBA/多机种模拟器 + 方便游玩/TAS/改 ROM 的工具；
> 验收以真机/参考实现（mGBA / melonDS）为基准，游戏只作验收用例。详见 [0-项目总目标.md](0-项目总目标.md)。
>
> **本文性质**：用户反馈“NDS 玩起来像实机的 95%，动画和操作都慢一点”之后的**实测与修复**。
> 分层文档已同步：[1-前端 §4.0.2](1-前端与框架.md)、[3.3 NDS](3.3-NDS.md)。

## 结论先行

**不是核心慢，是前端排帧丢了画面 + 排帧等待超时。**

| 指标 | 修前 | 修后 |
|---|---|---|
| NDS 核心实际帧率 | 59.8 fps（核心自报 59.898） ✅ | 59.8 fps ✅ |
| 窗口实际重绘 | **47.0~47.5 fps（掉 21%）** | **59.8 fps（1:1）** |
| 帧间隔 >25ms | **8~14 次/秒，最大 31ms** | **0 次/秒，最大 17.2~18.8ms** |
| GBA（同一套代码） | 同样 47 fps | 59.8 fps，最长 17.3ms |
| 音频队列 | 10~37ms 抖动、欠载持续增长 | ≈16ms 稳定、欠载不再增长 |

也就是说：仿真速度一直是 100%，但**每秒有 1/5 的画面没显示**，并且**每秒约 8 次“一帧停两帧时间”**，
合起来就是“轻微卡顿 / 慢半拍”的手感。证据：`_scratch\nds-pacing-20261126.txt`，工具 `tools\bin\NdsSpeedTest.exe`。

## 1. 怎么量的

- `src\LibretroCore.cs` 加 `FrameCount`（每 `retro_run` +1）；
- `src\MainForm.cs` 加重绘计数/耗时/帧间隔直方图（`PaintCount`/`PaintTicks`/`MaxPaintGapMs`/`LongPaintGaps`）；
- `src\LibretroCore.cs` 加帧间隔统计（`RunGapTiny/Mid/Long`、`MaxFrameMs`、`SlowFrames`）；
- 工具 `tools\bin\NdsSpeedTest.exe <rom> [core] [--secs N]`：跑真实 MainForm，逐秒打印
  `emu 帧率 / paint 帧率 / 帧间隔分布 / 单帧核心耗时 / 音频队列 / 欠载`。
- 单帧核心耗时实测 ~1ms（没有慢帧、没有 JIT 抖动）→ 排除“核心算不动”。

## 2. 两个根因

### 2.1 重绘靠 15ms 的 WM_TIMER 轮询 → 最多 ~47 帧/秒

`MainForm._timer`（`Interval=15`）在 Tick 里看 `_core.FrameReady` 才 `Invalidate()`。
`WM_TIMER` 的真实分辨率约 15.6ms，且和其它消息同队列、会合并，实测只有 47 帧/秒。
60fps 的核心画面有 21% 根本没被画出来（有些帧显示两次、有些一次都没有）。

### 2.2 `Thread.Sleep` 在本进程偶发超时 15ms

把 `Thread.Sleep(14)` 的请求/实际都记下来：`sleepOver` 每秒都有一次 **15.2~16.2ms** 的超时
（= 睡成 ~29ms），正好是两帧的时间。用独立小探针 `Sleep(15)` 400 次最大 16.3ms，
说明是**本进程**（WinForms + waveOut + 60Hz 重绘）里的调度问题，不是系统定时器精度。
原来“只按音频队列 >30ms 就等”的节拍，再叠上这个睡眠超时，就出现“两帧连发 + 停 31ms”。

## 3. 修法

1. **每帧触发重绘**（不再轮询）：`LibretroCore.FrameDone`（渲染线程）→
   `MainForm.OnCoreFrameDone` 用 `Interlocked` 合并后 `PostMessage(Window, WM_APP+1)`；
   `WndProc` 里 `Invalidate(); Update();` 立刻画（一帧 0.45ms）。15ms 定时器保留兜底。
2. **高精度排帧**：新增 `src\FrameClock.cs`，`CreateWaitableTimerExW(CREATE_WAITABLE_TIMER_HIGH_RESOLUTION)`
   等绝对时刻（Win10 1803+，精度 ~0.5ms），失败退回 Sleep。排帧改成**墙钟 16.7ms 一帧**。
3. **音频队列降级为安全阀 + 慢速纠偏**：>60ms 才等；目标队列 32ms；
   每帧按 `(q-32)*0.02` 微调睡眠（±0.6ms），吸收声卡时钟漂移，避免长时间累积漂移后欠载。
   目标从 20ms 提到 32ms 的原因：20ms 时 GBA 10 秒会多欠载 ~600 帧（约 18ms 的断音），32ms 后欠载不再增长。

## 4. 副作用 / 边界

- 每帧一次同步 `Update()`：约 0.45ms/帧、2~3% 单核；没有忙等（Sleep 部分交给高精度定时器）。
- 最小化时不画（`WindowState == Minimized` 跳过 `Update()`）。
- 关窗“SRAM 补写”那段 `_core.Run()` 也会触发 `FrameDone`，句柄已销毁时有 try/catch 兜底。
- 暂停/逐帧/倒带/联机走各自原来的分支，没有改。
- **GB/GBA 同样受益**（同一套 RunLoop），实测 GBA 也从 47 → 59.8 帧/秒。
- 手感（“像不像实机”）最终要用户自己试；我能给的硬指标是：帧率 1:1、帧间隔 ≤17.3ms、无 >25ms 长间隔。

## 5. 改动清单

| 文件 | 改动 |
|---|---|
| `src\LibretroCore.cs` | `FrameCount`、`FrameDone` 回调、帧耗时/间隔诊断字段 |
| `src\MainForm.cs` | 每帧 PostMessage 触发重绘（`WM_APP+1` + `WndProc`）；墙钟排帧 + 音频安全阀/纠偏；诊断字段 |
| `src\FrameClock.cs` | 新增：高精度可等待定时器封装 |
| `tools\NdsSpeedTest.cs` | 新增：真实 MainForm 的帧率/排帧/音频实测工具 |
| `_scratch\nds-pacing-20261126.txt` | 实测证据（修前原因 + 修后逐秒数据） |

## 6. 回归（本轮实跑）

| 用例 | 结果 |
|---|---|
| `tools\bin\MainFormStateTest.exe <晓月.gba>` | `[done] all ok` |
| `tools\bin\MainFormStateTest.exe <Wario Land 1.gb>` | `[done] all ok` |
| `tools\bin\SettingsTabsTest.exe` | `[done] all ok` |
| `tools\bin\CrossCoreTest.exe`（空→GBA、空→NDS） | `exit=0 done` |
| `tools\bin\NdsSpeedTest.exe` NDS 30 秒 | avg_emu=59.8 / avg_paint=59.8，long gaps=0 |
| `tools\bin\NdsSpeedTest.exe` GBA 10 秒 | avg_emu=59.7 / avg_paint=59.8，long gaps=0 |

## 7. 复现 / 回滚

```powershell
$R='C:\Users\wxj85\Desktop\RetroTool'
$nds='D:\模拟器\NDS\rom\004 恶魔城 汉化版3个 041-043\041.恶魔城 苍月的十字架(简)(汉)(sh.nds'
# 逐秒帧率/排帧/音频
& "$R\tools\bin\NdsSpeedTest.exe" "$nds" "$R\cores\melonDS_libretro.dll" --secs 20
# 证据文件（修前/修后对照 + 本次逐秒输出）
notepad "$R\_scratch\nds-pacing-20261126.txt"
```

回滚点：`C:\dev\_backup-nds-pacing-20261126_2152\`（**本轮修复后**的 exe + `src\*.cs`）、
`C:\dev\_backup-nds-save-20261126_2123\`（**本轮修复前**的旧 exe + `src\*.cs`；回滚=拷回旧 exe/源码重编）。
本轮前端：`RetroTool.exe` = 297,472 B @2026-11-26 21:5x（`build.ps1` 每次构建 PE 时间戳不同，SHA 会变，别拿哈希当判据）。

## 8. 还没做 / 下一步

- 4K/多开/低配下的长测（现在只在本机 3840×2160 @300% DPI 跑过）；
- 可变刷新率（VRR）适配：目前固定 16.7ms 墙钟，没有对齐显示器刷新；
- 如果用户仍觉得“比实机慢”，下一步用**同一段过场动画**在实机/模拟器里对齐帧数（录屏数帧），
  确认是“显示节奏”还是“游戏逻辑速度”，再决定要不要动核心的 fps。
