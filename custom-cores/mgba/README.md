# mGBA · 自改 netlink 源码归档

- 部署版本：`0.10.5-ttver1-20261216`；部署位置：GB 与 GBA 目录的 `mgba_libretro.dll`（同一文件）。
- 上游：<https://github.com/mgba-emu/mgba>，0.10.5；许可证 MPL-2.0，见 [LICENSE](LICENSE)。
- 本归档的实际工作源：`C:\dev\netlink-full\mgba-netlink`。
- 干净对照源：`C:\dev\netlink-pristine\mgba-netlink`。

## 文件

- `mgba-0.10.5-ttver1-20261216.patch`：从干净对照源到当时工作树的统一补丁，涉及 11 个改动文件。
- `changed-files/`：这 11 个文件的改后副本（保持相对路径），用于即使找不到本机对照源也能直接查阅。

改动内容包括 netlink 联机线、GBA 锁步 IPC、joybus、GB RTC、libretro 入口和版本串标注等。
补丁是在本机对照源上生成的；如需从上游重建，可先将补丁应用到对应上游/干净源并核对构建说明
（[GBA 联机交接](../../handover/3.1.1.2-联机-锁步移植.md)、[3.43 版本标注](../../handover/3.43-核心ttver版本标注.md)）。

源码未重新编译；部署二进制与哈希见上级 `manifest.tsv`。既有验收与失败边界以交接档为准。
