# RetroTool 自改核心源码归档

这里归档的是 **RetroTool（TT-Emulator）自己修改或自行编译的核心源码材料**，不是上游原版核心合集。
运行用的 DLL/EXE 不提交到 Git 分支（体积大、二进制不适合版本库），但每个归档条目都在
`manifest.tsv` 里登记了对应的已部署文件名、版本、字节数、SHA-256 和许可证。

| 核心 | 实测版本串 | 本目录归档材料 |
|---|---|---|
| mGBA | `0.10.5-ttver1-20261216` | [mgba](mgba/README.md)：相对干净对照源码的完整补丁 + 11 个改后文件 |
| melonDS DS | `1.4.0-ttver10-20261221` | [melondsds](melondsds/README.md)：melonds-ds 包装层、melonDS fork、配套 WiFi 服务的完整工作源码 |
| Azahar | `2127.0.1-ttrewind2-ttlink1-ttver1-20261220` | [azahar](azahar/README.md)：ttrewind2、ttlink1 补丁、构建说明与 `GIT-TAG` |
| FBNeo | `v1.0.0.03-ttver1-20261216` | [fbneo](fbneo/README.md)：基于 `d31b388` 的完整补丁 + 6 个改后文件 |
| Cemu | `2.6-411-gb487cb70-ttver1-20261216` | [cemu](cemu/README.md)：修改过的 `src/` 完整源码快照与许可证 |
| Vita3K | `v0.2.1 4250 66ddb35d6-ttver1-20261216` | [vita3k](vita3k/README.md)：基于 `5ca83a8` 的补丁、16 个改后文件、2 个新增源码文件 |

另：NDS 本地联机的独立进程 **RetroToolNdsWifiService r88**（`8C02FEE1…`）是自编组件，
其源码随 melonDS DS 的 [wifi-service](melondsds/source/wifi-service) 一并归档。

## 核验

`manifest.tsv` 同时登记了 6 个自改 libretro 核心和配套 WiFi 服务的已部署二进制哈希；
可用 `Get-FileHash -Algorithm SHA256 <文件>` 对照。源码的完整快照/补丁是本轮从实际工作树导出，
没有重新编译或替换任何部署件。

## 边界

- 本目录保存的是**源码与构建线索**，不会把已编译 DLL/EXE 变成 Git 跟踪对象。
- 归档不代表所有核心功能已验收。各核心的实测结论、失败实验与回滚路径见 `handover/` 对应文档；
  当前状态以 [HANDOFF.md](../HANDOFF.md) 和 [5.8 实现交接](../handover/5.8-实现-NDS-WFC前端独立profile与双实例在线搜索-20261223.md) 为准。
- 当前最前沿的 NDS ttver10 / WiFi 服务仍是联机实验路线：本地 netlink 有已验证档位也有失败档位，
  WFC 只验到真实搜索页与双实例同时搜索，**尚未匹配真人对手、未进入比赛**。
