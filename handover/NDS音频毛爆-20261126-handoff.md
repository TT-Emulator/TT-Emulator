# 【会话交接】NDS/GBA 音频“轻度毛爆”排查（2026-11-26 深夜，第 2 轮）

> **结论先行**：
> 1. 上一轮改排帧**确实引入了一个可量化的音频回归**：启动瞬间的音频欠载（补零）从 40ms 变成 80ms
>    （NDS 1304→2612 个样本、GBA 650→964）——补零就是波形断口，能听成“毛爆”。**已修**：
>    开机预填从 30ms 改成“整条 waveOut 缓冲链 + 10ms”，修后 GBA 启动欠载 **964→0**、NDS **2612→1962**
>    （剩下的 NDS 欠载都发生在开机静音段，`clicks=0`，听不见）。
> 2. 另外把 melonDS 的两项音频选项从“默认”改成**质量增强**：`melonds_audio_interpolation=Cubic`、
>    `melonds_audio_bitrate=16-bit`（melonDS 源码注释：插值是“对原硬件的改进”）。实测核心输出
>    大跳变（>0.35）从 6 次降到 3 次（同样的 2.5 秒冒烟）。
> 3. **但用户描述的“片头动画毛爆”没能客观复现**：用 WASAPI loopback 录同一段内容做新旧构建 A/B，
>    毛刺指标完全一致（见 §2）。所以要么是旧问题（一直存在），要么发生在特定时刻/设备上。
>    为此加了可量化的 `clicks=`（“有声音时”的欠载次数）和若干 A/B 开关，下次听到可以精确锁定。
>
> **需要用户配合的一件事**：听到毛爆时跑 `RetroTool.exe <rom> --smoke`（2.5 秒）或正常玩，把
> `smoke-info.txt` 里的 `audio_stats=` 发我；或开 `RETROTOOL_AUDIO_DBG=1` 后把 `notes\audio-dbg-*.txt`
> 里对应时间点的行发我。

## 1. 本轮实际改了什么

| 文件 | 改动 | 可量化效果 |
|---|---|---|
| `src\AudioPlayer.cs` | 开机预填 = `bufferFrames*BufferCount + 10ms`（原 30ms），盖住整条 waveOut 缓冲链 | GBA 启动欠载 964→**0**；NDS 2612→1962（静音段） |
| `src\AudioPlayer.cs` | 新增 `AudibleUnderruns`（只在上一块有声音时计数）、`DroppedSamples` | smoke 里 `clicks= dropped=`，能区分“静音段补零”与“真毛爆” |
| `src\MainForm.cs` | melonDS 选项 `melonds_audio_interpolation=Cubic`、`melonds_audio_bitrate=16-bit`；可用 `RETROTOOL_NDS_AUDIO_INTERP` / `RETROTOOL_NDS_AUDIO_BITS` 覆盖（None/Cosine/Cubic；10-bit/16-bit） | 核心输出 >0.35 跳变 6→3 次 |
| `src\MainForm.cs` | 新增排帧/重绘 A/B 开关：`RETROTOOL_PACING=audio`（旧音频憋帧）、`RETROTOOL_REPAINT=timer`（旧 15ms 定时器） | 用户可以一键回到旧行为对比 |
| `src\LibretroCore.cs` | 新增 `RETROTOOL_AUDIO_DUMP=<path>`：把核心音频原样落 16bit/32768 裸 PCM | 能判断“核心给的数据”还是“播放层”有问题 |

## 2. 证据：新旧构建 A/B（同一段内容，音量 100%）

工具：`_scratch\audio-monitor.exe`（WASAPI loopback 录系统播放）+ 新增 `_scratch\wav-drop.exe`
（电平 / 50ms 断流窗口 / >0.35 大跳变 / hf_ratio=平均相邻差÷RMS）。

| 用例 | peak | rms | 断流窗口 | 大跳变 | hf_ratio |
|---|---|---|---|---|---|
| GBA 开机动画 · 旧构建（20:45） | 0.543 | 0.0611 | 0 | 0 | 0.097 |
| GBA 开机动画 · 新构建（排帧后） | 0.548 | 0.0611 | 0 | 0 | 0.097 |
| 苍月片头 · 旧构建 | 0.263 | 0.0141 | 0 | 0 | 0.192 |
| 苍月片头 · 新构建 | 0.260 | 0.0135 | 0 | 0 | 0.184 |

即：**排帧改动没有在录音里留下可测的毛刺**。唯一测到的回归是“启动欠载翻倍”，已经在 §1 修掉。

## 3. 已知的、能解释“毛爆”的机制（按可能性）

1. **启动欠载补零**（已修）：新排帧让启动补零从 40ms 变 80ms，落在开机/片头第一声附近就是“毛”。
2. **melonDS 默认不插值**（已改 Cubic）：SPU 默认 `InterpType=0`，源码注释写明“不插值 = 原硬件行为，
   插值是对硬件的改进”。默认输出高频发沙；改成 Cubic 后大跳变减半。
3. **设备侧欠载（feeder 迟发）**：如果 `waveOut` 回调线程被调度延迟，设备会短暂没数据，但环形缓冲
   并不空 → 我们的 underrun 计数抓不到。只能靠加缓冲（`BufferCount 4→6`）或提线程优先级缓解，本轮没动。
4. **特定时刻（换 ROM / 开关设置 / 音频设备切换）**：`ReopenAudio` 会重建 ring 与 fade，期间可能有一下杂音。

## 4. 怎么定位下一次“我听到了”

```powershell
$R='C:\Users\wxj85\Desktop\RetroTool'
# A) 快速冒烟，看 audio_stats 里的 clicks / dropped
& "$R\RetroTool.exe" "<rom>" --smoke
Get-Content "$R\smoke-info.txt" | Select-String 'audio_stats'
#     clicks>0  = 有声音时的欠载（这就是能听见的毛爆，有据可查）
#     dropped>0 = 环形缓冲满丢样本（波形断口）
# B) 开日志复现：听到毛爆的那一刻记下时间，然后看日志
$env:RETROTOOL_AUDIO_DBG='1'
& "$R\RetroTool.exe" "<rom>"
#    日志：notes\audio-dbg-<pid>.txt（underrun / fade / ramp / onset 行都带时间）
# C) 想对比“是不是排帧改的”：
$env:RETROTOOL_PACING='audio'      # 旧节拍（按音频队列憋帧）
$env:RETROTOOL_NDS_AUDIO_INTERP='None'   # NDS 音频不插值（最接近真机，默认 Cubic）
$env:RETROTOOL_REPAINT='timer'     # 旧重绘
# D) 想把核心原始音频录下来（判断核心还是播放层）：
$env:RETROTOOL_AUDIO_DUMP='C:\Users\wxj85\Desktop\RetroTool\_scratch\a.pcm'
```

## 5. 边界

- 录音 A/B 用的是**系统回放的 48k 混音结果**，不是设备原始流；极短（<1 样本）的毛刺可能被混音器抹平。
- 本轮没有改 `AudioPlayer` 的重采样算法（仍是线性）；如果用户设备不是 32768/48k，重采样失真会存在。
- 没有加“buffer 数量/延迟”设置项；如果确认是设备侧欠载，下一步做 BufferCount 6 + 喂数线程优先级。
- NDS 冒烟里仍有 1962 个样本欠载（开机静音段，`clicks=0`），不影响听感，但计数上不干净。

## 6. 回归

| 用例 | 结果 |
|---|---|
| NDS 冒烟 | `platform=NDS`；`audio_stats=underrun=1962 clicks=0 dropped=0` |
| GBA 冒烟 | `platform=GBA`；`audio_stats=underrun=0 clicks=0 dropped=0` |
| GBA/GB 存档回归 | `MainFormStateTest` 均 `[done] all ok` |
| 帧率（排帧修复未回退） | NDS/GBA `avg_emu≈59.8`，`long gaps=0`，最长帧间隔 17.2ms |

## 7. 回滚点

- `C:\dev\_backup-nds-pacing-20261126_2152\`（排帧修复后的 exe + `src\*.cs`）
- `C:\dev\_backup-nds-save-20261126_2123\`（更早）
- 当前 `RetroTool.exe` = 299,008 B @2026-11-26 22:03（每次 build 的 SHA 会变，认大小+时间）

## 8. 按用户线索重测：片头在 19–75 秒（98.5 秒核心 PCM）

用户提示：苍月的片头动画要在主菜单停留几十秒才播。于是跑了 **95 秒** 并 dump 核心原始 PCM
（`RETROTOOL_AUDIO_DUMP`，32768Hz/16bit，全音量、不经混音器），再转 WAV 分析：

| 指标 | 结果 |
|---|---|
| 时长 / 峰值 | 98.53 s / **0.500**（片头音乐段 19–75 s 稳定 0.49–0.50） |
| 有声时的音频断流（100ms 窗） | **1 处**：t=19.70s（峰值 0.114、73% 样本为 0）＝标题音乐→片头的正常切换 |
| 回放层欠载 `clicks` / 丢样本 `dropped` | **0 / 0**（整段 100 s） |
| 相邻样本大跳变 >0.35 | **60 次**（98.5 s 内） |
| 大跳变位置 | 不在帧批次边界上（`idx%547` 散布），是核心输出的高频毛刺，不是拼接断口 |

**结论**：片头段的“毛”不是缓存断流（`clicks=0`、没有补零），而是 **melonDS 默认不插值带来的
高频发沙**（源码：`InterpType=0` 才是原硬件行为）。已把默认改成 `Cubic` + `16-bit`，并做成
**设置 → NDS → 音频插值**（None / Cosine / Cubic）可调，`settings.ndsinterp` 持久化。

仍需要用户按耳朵定：Cubic 是否把片头那股毛压下去；如果 Cubic 反而变闷，就换 Cosine 或 None。
如果三个都不对，下一步给前端加一个可选的“柔和低通”（约 13kHz 二阶，标注为**非真机**）。

### 8.1 最快的 A/B 方法

```powershell
$R='C:\Users\wxj85\Desktop\RetroTool'
# 1) 图形界面：设置 → NDS → 音频插值 → None / Cosine / Cubic（改完要重新打开游戏）
# 2) 或环境变量（不改设置，只影响本次启动）：
$env:RETROTOOL_NDS_AUDIO_INTERP='None'   # 最接近真机（默认 Cubic）
& "$R\RetroTool.exe" "<苍月.nds>"
# 3) 想排除"Windows 混音器 32768→48k 重采样"：强制 48k 输出（前端线性重采样）
$env:RETROTOOL_AUDIO_RATE_MODE='fixed'
```