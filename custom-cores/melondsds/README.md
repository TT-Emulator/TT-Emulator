# melonDS DS · ttver10 与独立 WiFi 服务源码归档

- 部署版本：`1.4.0-ttver10-20261221`；核心：`cores/NINTENDO_DS/core/melondsds_libretro.dll`。
- 配套进程：`RetroToolNdsWifiService.exe`，r88，2026-12-22，源码哈希与部署备份一致。
- 上游：<https://github.com/JesseTG/melonds-ds>（1.4.0）与 melonDS fork；GPL-3.0，许可证副本在 `licenses/`。

## 源码树

| 目录 | 内容 |
|---|---|
| `source/melonds-ds-budget/` | melonDS DS 包装层工作源（CMake 版本串 `ttver10-20261221`，含 `wifi_service_client.cpp` 等） |
| `source/melonDS-jtg-budget/` | 配套 melonDS fork 工作源（`src/Wifi.cpp`、锁步/WiFi 状态机等） |
| `source/wifi-service/` | `RetroToolNdsWifiService` 的 `include/`、`src/`、`test/` 源码（已排除 `.obj` 等编译中间件） |

这三棵树是 2026-12-22/23 工作源的整体快照；归档时排除了 `wifi-service` 的 `.obj` 编译中间件及
上游测试夹具 `melonds-ds-budget/test/nds/*.nds`（避免把 ROM 二进制放进源码库，原工作树不受影响）。部署核心实测 SHA-256
`216949DCBD7DDCC24C618E2FD59E726E53E6B04BFBDAE2EA35D95999B358A376`（9,720,433 B），
构建输出 `C:\dev\melondsds-build-budget\src\libretro\melondsds_libretro.dll` 与部署同哈希。
部署服务 `8C02FEE12FCE37DA0C22CB50161584B067311255325C311AC5474CD1A187073A`（729,929 B）。
备份的部署源码 `service_mp.cpp` 与这里 `source/wifi-service/src/service_mp.cpp` 同哈希。
归档仅给 `melonds-ds-budget/.gitattributes` 追加了一条 `LICENSE -text`（覆盖上游的 `LICENSE text`），
让 Windows 全新克隆也逐字节保留原许可证文件、使 `SHA256SUMS.txt` 可复核；不改变任何程序逻辑。

## 说明与边界

- 本路线是独立 Wi‑Fi 服务锁步实验；部署档的 6ms 是**阻塞服务实验版**，有长帧/音频欠载边界；
  8ms 及多轮异步/VT 实验为失败结果，不能称为通用联机修复。
- `source/wifi-service` 还包含 2026-12-23 后续的 header-only 异步事务原型与测试；它们默认未接入、
  未改变 r88 默认路径，不代表已验收或已部署。
- 官方固定组合、WFC 前端实验与真机/探针证据分别见
  [3.3 NDS](../../handover/3.3-NDS.md)、[3.62 独立服务](../../handover/3.62-实验-ttver10独立WiFi服务进程阶段1.md)、
  [5.0 部署记录](../../handover/5.0-部署-NDS实验6ms与工具菜单临时模拟延迟档-20261222.md)、
  [5.1 卡顿诊断](../../handover/5.1-诊断-6ms每秒长帧与加入卡顿-音频缓冲临时缓解-20261222.md) 与
  [5.8 WFC 实现](../../handover/5.8-实现-NDS-WFC前端独立profile与双实例在线搜索-20261223.md)。
- WFC 目前只验到真实登录/搜索页及双 profile 同时搜索约 115 秒，**未匹配对手、未入赛道、未验收计时**。
