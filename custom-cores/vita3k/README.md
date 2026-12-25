# Vita3K · ttver1 源码归档

- 部署版本：`v0.2.1 4250 66ddb35d6-ttver1-20261216`。
- 上游：<https://github.com/WizzardSK/vita3k-libretro>，分支 `libretro`，基线提交 `5ca83a84d636d7f35ea5091763d18e11af914d4d`；许可证 GPL-2.0，见 [COPYING.txt](COPYING.txt)。
- 原工作源：`notes\_dl\vita3k-libretro`（`notes/` 不入 Git）。

## 文件

- `patches/vita3k-ttver1-20261216.patch`：相对基线提交的 16 个已跟踪文件补丁（约 2,900 行改动）。
- `new-files/`：补丁之外的两个新增源文件 `vita3k/libretro/libretro_mic.cpp`、`libretro_mic.h`，应用补丁后复制到工作树相应路径。
- `changed-files/`：16 个改后文件快照，便于直接审阅。

改动涉及 Vulkan 颜色/画面、overlay 触摸、麦克风桥、音频/输入接线与状态实验；即时存档当时仍暂停。
详见 [3.17–3.19 交接](../../handover/3.17-PSV-Vulkan与核心调试.md)、[3.25 麦克风](../../handover/3.25-DualSense麦克风.md) 与
[3.43 版本标注](../../handover/3.43-核心ttver版本标注.md)。归档不重新构建、不改变部署 DLL。
