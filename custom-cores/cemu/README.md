# Cemu · ttver1 修改源码快照

- 部署版本：`2.6-411-gb487cb70-ttver1-20261216`。
- 上游：<https://github.com/WizzardSK/cemu-libretro>（Cemu 的 libretro 分支）；许可证 MPL-2.0，见 [LICENSE.txt](LICENSE.txt)。
- 原工作源：`notes\_dl\research\wizzard\cemu-libretro-libretro`（`notes/` 不入 Git）。

## 归档方式

`source/src/` 是当时工作源 `src/` 的完整副本（889 个文件，约 15.6 MB），保持相对路径。
原下载副本不含 `.git` 元数据，无法本地生成可信的统一 diff，因此本归档采用完整源码快照，
不伪造上游基线补丁。重建时可将其覆盖到匹配的 WizzardSK/cemu-libretro 源码树上，再按
`handover/3.35`、`3.36` 和原构建目录 `C:\dev\cemu-libretro-build` 的步骤编译。

`changed-files.tsv` 记录源码中 2026-12-01 之后修改的 26 个文件（供人工审阅改动范围）。
主要改动：Both (Full) 双屏布局、触摸/6 轴/麦克风桥、Cemu 原生软键盘 ImGui 输出到 libretro、
版本串标注。验收与已知退出码边界见
[3.35 WiiU 双屏与手柄](../../handover/3.35-WiiU-双屏与PSV式手柄.md)、
[3.36 原生软键盘](../../handover/3.36-WiiU-Cemu原生软键盘-核心ImGui计划.md)。
