# Azahar · ttrewind2 / ttlink1 源码归档

- 部署版本：`2127.0.1-ttrewind2-ttlink1-ttver1-20261220`。
- 上游：<https://github.com/azahar-emu/azahar>，许可证 GPL-2.0-or-later（[LICENSE.txt](LICENSE.txt)）。
- 本目录保留 `cores/NINTENDO_3DS/source/` 的补丁与说明；运行时 DLL 不入 Git。

## 文件

- `azahar-2127.0.1-ttrewind2.patch`：反转增量快速倒带改动。
- `azahar-2127.0.1-ttlink1-incremental.patch`：本机双开 UDS 房间、`retro_local_link_*` 导出与 DLP 标题兜底改动。
- `ttver1-GIT-TAG.txt`：版本串标记依据。
- `README.md`：原构建/改动/回滚说明（从核心源码说明目录移入本归档）。

重建步骤与已验证边界（3DS 倒带/本地联机）以该 README 和
[3.48 计划](../../handover/3.48-计划-NDS与3DS本地联机完善.md) 为准。
