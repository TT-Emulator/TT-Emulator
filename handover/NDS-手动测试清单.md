# NDS 本机双开联机 · 手动测试清单（2026-11-28）

> 给用户手动验收用。自动化测试已暂停，等这份清单的结果再决定下一步。

## 0. 当前交付物

- 程序：`RetroTool.exe`（438,272 B，SHA-256 `BC252D2C…`）
- 联机核心：`cores\melondsds_libretro.dll`（9,341,174 B，SHA-256 `0886FB11…`）
  - 自适应收包超时：起步 6ms，超时后放宽到 12ms，收到包回 6ms
- 原版核心：`cores\melondsds_libretro_stock.dll`（1.4.0，前端会拒绝它开联机）
- 8ms 二进制补丁核心：`cores\melondsds_libretro_binpatch8ms.dll`（回退/对照用）

## 1. 开始前

- 最好等团队测试结束（`D:\NdsTeam\_test-active.flag` 不存在、NdsTeam 进程退出），避免抢 CPU；
- 关掉其他模拟器/录屏，保证两个实例都能跑满 60fps；
- 游戏：`D:\模拟器\NDS\rom\002 玛丽 星之卡比汉化版12个 020-031\024.马里赛车DS(简)(汉)(廖小强).nds`

## 2. 启动方式（二选一）

**A. 菜单**
菜单 **工具 → NDS 联机（本机双开：1P + 2P）**，会自动开两个窗口。

**B. 命令行**
```
RetroTool.exe "…\024.马里赛车DS(简)(汉)(廖小强).nds" --nds-link 1 --nds-link-port 48030 --nds-link-token AABBCCDD
RetroTool.exe "…\024.马里赛车DS(简)(汉)(廖小强).nds" --nds-link 2 --nds-link-port 48030 --nds-link-token AABBCCDD
```

## 3. 测试路径

1. 两个窗口都选 **多人游戏**；
2. 1P 选 **创建小组**，2P 选 **加入**；
3. 大厅应显示 **2/8**，双方都能看到对方；
4. 1P 开始：**VS → 选人 → 卡丁车 → 规则 → 开跑**；
5. 至少跑到比赛中段（计时 > 0:05）。

## 4. 重点观察（按过去的问题）

- 大厅/选人/开跑瞬间是否明显卡一下；
- 音乐是否断续；
- 是否出现 **Communication error** 或退回菜单（过去约 90 秒附近偶发）；
- 哪一边更卡（过去 2P/客户端更明显）。

## 5. 需要记录的信息

- 成功了几次、失败几次、失败在哪一步；
- 卡顿发生在哪些画面（大厅/选人/开跑/比赛中）；
- 日志：`notes\nds-link.log`，其中有逐秒
  `perf role=P1 fps=… maxFrame=… slow+=… audio_underrun+=… clicks+=…`；
- 如果方便，截一张大厅 2/8 和一张比赛画面。

## 6. 出问题时的回退

- 若是联机核心导致异常：把 `cores\melondsds_libretro.dll` 换回
  `cores\melondsds_libretro_stock.dll`（单机可用，联机会被前端拒绝）；
- 若想对照 8ms 补丁版手感：目前前端只认 ttver 核心，补丁核心只能通过探针测试，
  不建议手动替换（会被门禁拒绝）。

## 7. 已知边界（避免误判）

- 本机双开仍有 **P2 侧约每天 1~3 次 30~50ms 的顿感**；绝对 `p99≤20ms` 还没做到；
- 单向 5ms 延迟就会掉线（DS 无线回包窗口 ~1ms），所以互联网不是改 IP 就能通；
- 互联网“模拟本地无线”需要另做中继/同步（见 `handover\3.3-NDS.md §2.28`）。
